using System;
using MellMash.Audio.Playback;
using MellMash.Core.Model;
using Xunit;

namespace MellMash.Tests;

public class MixEngineTests
{
    private sealed class FakeSource : IAudioSource
    {
        public int SampleRate => 44100;
        public int Channels => 2;
        public long LengthSamples => 44100 * 10;
        public long PositionSamples { get; set; }

        public float Value { get; set; } = 1.0f;

        public int Read(float[] buffer, int offset, int count)
        {
            for (int i = 0; i < count; i++)
                buffer[offset + i] = Value;
            PositionSamples += count / 2;
            return count;
        }

        public void Dispose() { }
    }

    [Fact]
    public void MixEngine_Mixes_Two_Clips()
    {
        var project = new Project { SampleRate = 44100 };
        var clip1 = new Clip
        {
            Id = Guid.NewGuid(),
            MemeId = "a",
            SlotStartSamples = 0,
            SlotEndSamples = 100,
        };
        var clip2 = new Clip
        {
            Id = Guid.NewGuid(),
            MemeId = "b",
            SlotStartSamples = 0,
            SlotEndSamples = 100,
        };
        project.Clips.Add(clip1);
        project.Clips.Add(clip2);

        var srcA = new FakeSource { Value = 0.5f };
        var srcB = new FakeSource { Value = 0.3f };

        IAudioSource? Factory(Clip c) =>
            c.Id == clip1.Id ? srcA :
            c.Id == clip2.Id ? srcB : null;

        var mixer = new MixEngine(project, Factory);
        var buffer = new float[200];
        var read = mixer.Read(buffer);

        Assert.Equal(buffer.Length, read);
        Assert.InRange(buffer[0], 0.799, 0.801);
        Assert.InRange(buffer[1], 0.799, 0.801);
    }

    [Fact]
    public void MixEngine_Clips_Before_Start_Are_Silent()
    {
        var project = new Project { SampleRate = 44100 };
        var clip = new Clip
        {
            MemeId = "a",
            SlotStartSamples = 10000,
            SlotEndSamples = 20000,
        };
        project.Clips.Add(clip);

        var src = new FakeSource { Value = 1.0f };
        var mixer = new MixEngine(project, c => src);
        mixer.MasterPositionSamples = 0;

        var buffer = new float[200];
        mixer.Read(buffer);

        for (int i = 0; i < buffer.Length; i++)
            Assert.Equal(0.0f, buffer[i]);
    }
}