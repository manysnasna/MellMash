using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MellMash.Dsp.Render;

public sealed record RenderParams
{
    public string MemeId { get; init; } = string.Empty;
    public long SrcInSamples { get; init; }
    public long SrcOutSamples { get; init; }
    public double Speed { get; init; } = 1.0;
    public double Pitch { get; init; } = 0.0;
    public double Formant { get; init; } = 0.0;

    public string ComputeCacheKey()
    {
        var sb = new StringBuilder();
        sb.Append(MemeId).Append('|');
        sb.Append(SrcInSamples).Append('|');
        sb.Append(SrcOutSamples).Append('|');
        sb.Append(Speed.ToString("F6", CultureInfo.InvariantCulture)).Append('|');
        sb.Append(Pitch.ToString("F6", CultureInfo.InvariantCulture)).Append('|');
        sb.Append(Formant.ToString("F6", CultureInfo.InvariantCulture));

        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        var hash = SHA1.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}