using System.IO;
using NAudio.Wave;

namespace MellMash.Audio.Waveform;

public static class AudioLoader
{
    public static float[] ReadAllSamples(string path)
    {
        using var reader = new AudioFileReader(path);
        var channels = reader.WaveFormat.Channels;

        if (channels != 1 && channels != 2)
            throw new System.InvalidOperationException($"Unsupported channel count: {channels}");

        const int chunkFrames = 4096;
        var buffer = new float[chunkFrames * channels];
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        int read;
        do
        {
            var span = new System.Span<float>(buffer);
            read = reader.Read(span);

            for (int i = 0; i < read; i += channels)
            {
                if (channels == 1)
                {
                    writer.Write(buffer[i]);
                    writer.Write(buffer[i]);
                }
                else
                {
                    writer.Write(buffer[i]);
                    writer.Write(buffer[i + 1]);
                }
            }
        } while (read > 0);

        writer.Flush();
        var bytes = ms.ToArray();
        var result = new float[bytes.Length / 4];
        for (int i = 0; i < result.Length; i++)
            result[i] = System.BitConverter.ToSingle(bytes, i * 4);
        return result;
    }
}