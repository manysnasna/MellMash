using System.IO;
using NAudio.Wave;

namespace MellMash.Audio.Waveform;

public static class AudioLoader
{
    public static float[] ReadAllSamples(string path)
    {
        using var reader = new AudioFileReader(path);
        if (reader.WaveFormat.Channels != 2)
            throw new System.InvalidOperationException($"Expected stereo, got {reader.WaveFormat.Channels} channels");

        const int chunkFrames = 4096;
        var buffer = new float[chunkFrames * 2];
        using var ms = new MemoryStream();
        var writer = new BinaryWriter(ms);

        int read;
        do
        {
            var span = new System.Span<float>(buffer);
            read = reader.Read(span);
            for (int i = 0; i < read; i++)
                writer.Write(buffer[i]);
        } while (read > 0);

        writer.Flush();
        var bytes = ms.ToArray();
        var result = new float[bytes.Length / 4];
        for (int i = 0; i < result.Length; i++)
            result[i] = System.BitConverter.ToSingle(bytes, i * 4);
        return result;
    }
}