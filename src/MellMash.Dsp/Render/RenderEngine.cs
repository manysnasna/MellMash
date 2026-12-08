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

    public event Action<RenderJob>? JobStarted;
    public event Action<RenderJob, string>? JobCompleted;
    public event Action<RenderJob, Exception>? JobFailed;

    public RenderEngine(
        string toolsDir,
        string memesDir,
        RenderCache? cache = null,
        int workerCount = 4)
    {
        var cli = new CliRunner();
        _ffmpeg = new FfmpegRunner(toolsDir, cli);
        _rubberBand = new RubberBandRunner(toolsDir, cli);
        _cache = cache ?? new RenderCache();
        _memesDir = memesDir;

        _queue = Channel.CreateUnbounded<RenderJob>(new UnboundedChannelOptions
        {
            SingleReader = false,
            SingleWriter = false,
        });

        _workers = new Task[workerCount];
        for (int i = 0; i < workerCount; i++)
            _workers[i] = Task.Run(WorkerLoop);
    }

    private readonly string _memesDir;

    public async Task<string> RenderAsync(Clip clip, CancellationToken ct = default)
    {
        var memePath = Path.Combine(_memesDir, $"{clip.MemeId}.wav");
        if (!File.Exists(memePath))
            throw new FileNotFoundException($"Meme file not found: {memePath}");

        var pars = new RenderParams
        {
            MemeId = clip.MemeId,
            SrcInSamples = clip.SrcInSamples,
            SrcOutSamples = clip.SrcOutSamples,
            Speed = clip.Speed,
            Pitch = clip.Pitch,
            Formant = clip.Formant,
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

    private async Task WorkerLoop()
    {
        await foreach (var job in _queue.Reader.ReadAllAsync(_cts.Token))
        {
            if (job.Completion.Task.IsCompleted) continue;

            try
            {
                JobStarted?.Invoke(job);
                var resultPath = await RenderOne(job, _cts.Token);
                job.Completion.TrySetResult(resultPath);
                JobCompleted?.Invoke(job, resultPath);
            }
            catch (OperationCanceledException)
            {
                job.Completion.TrySetCanceled();
            }
            catch (Exception ex)
            {
                job.Completion.TrySetException(ex);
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
            var srcInSec = job.Params.SrcInSamples / 44100.0;
            var srcOutSec = job.Params.SrcOutSamples / 44100.0;
            var duration = srcOutSec - srcInSec;

            var trimmed = Path.Combine(tmpDir, "trimmed.wav");
            await _ffmpeg.TrimToFloat32Async(job.SourcePath, trimmed, srcInSec, duration, ct: ct);

            var rendered = Path.Combine(tmpDir, "rendered.wav");
            await _rubberBand.RenderAsync(
                trimmed,
                rendered,
                job.Params.Speed,
                job.Params.Pitch,
                job.Params.Formant,
                ct);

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