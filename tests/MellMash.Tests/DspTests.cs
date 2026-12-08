using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MellMash.Core.Model;
using MellMash.Dsp.Render;
using Xunit;

namespace MellMash.Tests;

public class RenderParamsTests
{
    [Fact]
    public void CacheKey_Stable_For_Same_Params()
    {
        var p1 = new RenderParams
        {
            MemeId = "test",
            SrcInSamples = 1000,
            SrcOutSamples = 2000,
            Speed = 1.2,
            Pitch = 2.0,
            Formant = -1.0,
        };
        var p2 = p1 with { };
        Assert.Equal(p1.ComputeCacheKey(), p2.ComputeCacheKey());
    }

    [Fact]
    public void CacheKey_Differs_On_Any_Change()
    {
        var p1 = new RenderParams
        {
            MemeId = "test",
            Speed = 1.2,
        };
        var p2 = p1 with { Speed = 1.3 };
        var p3 = p1 with { MemeId = "other" };
        var p4 = p1 with { Pitch = 1.0 };

        Assert.NotEqual(p1.ComputeCacheKey(), p2.ComputeCacheKey());
        Assert.NotEqual(p1.ComputeCacheKey(), p3.ComputeCacheKey());
        Assert.NotEqual(p1.ComputeCacheKey(), p4.ComputeCacheKey());
    }
}

public class RenderCacheTests
{
    [Fact]
    public void Cache_Creates_Directory()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"MellMashTest_{Guid.NewGuid():N}");
        try
        {
            var cache = new RenderCache(tmp);
            Assert.True(Directory.Exists(tmp));
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void Cache_Returns_Existing_File()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"MellMashTest_{Guid.NewGuid():N}");
        try
        {
            var cache = new RenderCache(tmp);
            var key = "testkey";
            var path = cache.GetPath(key);
            File.WriteAllText(path, "test");

            Assert.True(cache.TryGet(key, out var found));
            Assert.Equal(path, found);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }
}