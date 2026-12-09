using System;
using System.IO;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using MellMash.Core.Model;
using MellMash.Dsp.Cli;

namespace MellMash.Dsp.Render;

public sealed class RenderEngine : IDisposable
{
    private readonly FfmpegRunner _ffmpeg;
    private readonly RubberBandRunner _rubberBand;
    private readonly RenderCache _cache;
    private readonly Channel<RenderJob> _queue;
    private readonly Task[] _workers;
    private readonly CancellationTokenSource _cts = new();
    private readonly string _memesDir;
    private readonly Func<string, string?>? _memePathResolver;
    private readonly int _sampleRate;

    public event Action<RenderJob>? JobStarted;
    public event Action<RenderJob, string>? JobCompleted;
    public event Action<RenderJob, Exception>? JobFailed;

    public bool HasRubberBand => _rubberBand.Available;

    public RenderEngine(
        string toolsDir,
        string memesDir,
        RenderCache? cache = null,
        int workerCount = 4,
        Func<string, string?>? memePathResolver = null,
        int sampleRate = 44100)
    {
        var cli = new CliRunner();
        _ffmpeg = new FfmpegRunner(toolsDir, cli);
        _rubberBand = new RubberBandRunner(toolsDir, cli);
        _cache = cache ?? new RenderCache();
        _memesDir = memesDir;
        _memePathResolver = memePathResolver;
        _sampleRate = sampleRate;

        _queue = Channel.CreateUnbounded<RenderJob>(new UnboundedChannelOptions
        {
            SingleReader = false,
            SingleWriter = false,
        });

        _workers = new Task[workerCount];
        for (int i = 0; i < workerCount; i++)
            _workers[i] = Task.Run(WorkerLoop);
    }

    public async Task<string> RenderAsync(Clip clip, CancellationToken ct = default)
    {
        var memePath = ResolveMemePath(clip.MemeId);
        if (memePath is null)
            throw new FileNotFoundException($"Meme file not found for '{clip.MemeId}'");

        var pars = new RenderParams
        {
            MemeId = clip.MemeId,
            SrcInSamples = clip.SrcInSamples,
            SrcOutSamples = clip.SrcOutSamples,
            Speed = clip.Speed,
            Pitch = clip.Pitch,
            Formant = clip.Formant,
            SampleRate = _sampleRate,
            SourceTag = Fingerprint(memePath),
        };

        var cacheKey = pars.ComputeCacheKey();
        if (_cache.TryGet(cacheKey, out var cachedPath))
            return cachedPath;

        var job = new RenderJob(pars, memePath, cacheKey);
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        job.Completion = tcs;

        await _queue.Writer.WriteAsync(job, ct);

        using var reg = ct.Register(() => tcs.TrySetCanceled(ct));
        return await tcs.Task;
    }

    public string? ResolveMemePath(string memeId)
    {
        var resolved = _memePathResolver?.Invoke(memeId);
        if (resolved is not null && File.Exists(resolved))
            return resolved;

        var conventional = Path.Combine(_memesDir, $"{memeId}.wav");
        return File.Exists(conventional) ? conventional : null;
    }

    private static string Fingerprint(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return $"{info.Length}:{info.LastWriteTimeUtc.Ticks}";
        }
        catch
        {
            return path;
        }
    }

    private async Task WorkerLoop()
    {
        await foreach (var job in _queue.Reader.ReadAllAsync(_cts.Token))
        {
            var completion = job.Completion;
            if (completion is null || completion.Task.IsCompleted) continue;

            try
            {
                JobStarted?.Invoke(job);
                var resultPath = await RenderOne(job, _cts.Token);
                completion.TrySetResult(resultPath);
                JobCompleted?.Invoke(job, resultPath);
            }
            catch (OperationCanceledException)
            {
                completion.TrySetCanceled();
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
                JobFailed?.Invoke(job, ex);
            }
        }
    }

    private async Task<string> RenderOne(RenderJob job, CancellationToken ct)
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), "MellMash", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);

        try
        {
            var srcInSec = (double)job.Params.SrcInSamples / _sampleRate;
            var srcOutSec = (double)job.Params.SrcOutSamples / _sampleRate;
            var duration = Math.Max(0.001, srcOutSec - srcInSec);

            var trimmed = Path.Combine(tmpDir, "trimmed.wav");
            await _ffmpeg.TrimToFloat32Async(
                job.SourcePath, trimmed, srcInSec, duration, _sampleRate, ct);

            var rendered = Path.Combine(tmpDir, "rendered.wav");
            if (_rubberBand.Available)
            {
                await _rubberBand.RenderAsync(
                    trimmed, rendered,
                    job.Params.Speed, job.Params.Pitch, job.Params.Formant, ct);
            }
            else
            {
                await _ffmpeg.RenderAsync(
                    trimmed, rendered,
                    job.Params.Speed, job.Params.Pitch, _sampleRate, ct);
            }

            var finalPath = _cache.GetPath(job.CacheKey);
            File.Move(rendered, finalPath, overwrite: true);
            return finalPath;
        }
        finally
        {
            try { Directory.Delete(tmpDir, recursive: true); } catch { }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _queue.Writer.TryComplete();
        try { Task.WaitAll(_workers); } catch { }
        _cts.Dispose();
    }
}

public sealed class RenderJob
{
    public RenderParams Params { get; }
    public string SourcePath { get; }
    public string CacheKey { get; }
    internal TaskCompletionSource<string>? Completion { get; set; }

    public RenderJob(RenderParams pars, string sourcePath, string cacheKey)
    {
        Params = pars;
        SourcePath = sourcePath;
        CacheKey = cacheKey;
    }
}
