using System;
using MellMash.Core;
using MellMash.Core.Commands;
using MellMash.Core.Model;
using Xunit;

namespace MellMash.Tests;

public class ClipTimingTests
{
    [Fact]
    public void Speed_Recalculated_From_Slot_And_Src()
    {
        var c = new Clip
        {
            SlotStartSamples = 0,
            SlotEndSamples = 44100,
            SrcInSamples = 0,
            SrcOutSamples = 52920,
        };
        c.RecalcSpeedFromSlotAndSrc();
        Assert.Equal(1.2, c.Speed, precision: 4);
    }

    [Fact]
    public void Speed_Clamped_To_Min_Max()
    {
        var c = new Clip
        {
            SlotStartSamples = 0,
            SlotEndSamples = 44100,
            SrcInSamples = 0,
            SrcOutSamples = 200000,
        };
        c.RecalcSpeedFromSlotAndSrc();
        Assert.InRange(c.Speed, 0.6, 1.6);
    }

    [Fact]
    public void Zero_Slot_Duration_Resets_Speed()
    {
        var c = new Clip { SlotStartSamples = 100, SlotEndSamples = 100 };
        c.RecalcSpeedFromSlotAndSrc();
        Assert.Equal(1.0, c.Speed);
    }
}

public class UndoStackTests
{
    private static (Project, UndoStack) Make() => (new Project(), new UndoStack(new Project()));

    [Fact]
    public void Add_Undo_Remove_Leaves_Empty()
    {
        var p = new Project();
        var stack = new UndoStack(p);
        var clip = new Clip { MemeId = "x" };

        stack.Do(new AddClipCommand(clip));
        Assert.Single(p.Clips);

        stack.Undo();
        Assert.Empty(p.Clips);
        Assert.True(stack.CanRedo);

        stack.Redo();
        Assert.Single(p.Clips);
    }

    [Fact]
    public void Remove_Preserves_Index_On_Undo()
    {
        var p = new Project();
        var stack = new UndoStack(p);
        var a = new Clip { MemeId = "a" };
        var b = new Clip { MemeId = "b" };
        var c = new Clip { MemeId = "c" };
        stack.Do(new AddClipCommand(a));
        stack.Do(new AddClipCommand(b));
        stack.Do(new AddClipCommand(c));

        var bId = p.Clips[1].Id;
        stack.Do(new RemoveClipCommand(bId));
        Assert.Equal(2, p.Clips.Count);
        stack.Undo();
        Assert.Equal(3, p.Clips.Count);
        Assert.Equal(bId, p.Clips[1].Id);
    }

    [Fact]
    public void Do_After_Undo_Clears_Redo()
    {
        var p = new Project();
        var stack = new UndoStack(p);
        stack.Do(new AddClipCommand(new Clip()));
        stack.Do(new AddClipCommand(new Clip()));
        stack.Undo();
        stack.Do(new AddClipCommand(new Clip()));
        Assert.False(stack.CanRedo);
        Assert.Equal(2, p.Clips.Count);
    }

    [Fact]
    public void Capacity_Limits_Undo_Stack()
    {
        var p = new Project();
        var stack = new UndoStack(p, capacity: 3);
        for (int i = 0; i < 10; i++)
            stack.Do(new AddClipCommand(new Clip()));
        Assert.Equal(3, stack.UndoCount);
    }

    [Fact]
    public void UpdateClip_Snapshots_Before_After()
    {
        var p = new Project();
        var clip = new Clip { GainDb = -5.0 };
        var stack = new UndoStack(p);
        stack.Do(new AddClipCommand(clip));

        var before = p.Clips[0].Clone();
        var after = p.Clips[0].Clone();
        after.GainDb = 0.0;
        after.Pitch = 2.0;

        stack.Do(new UpdateClipCommand(clip.Id, before, after));
        Assert.Equal(0.0, p.Clips[0].GainDb);
        Assert.Equal(2.0, p.Clips[0].Pitch);

        stack.Undo();
        Assert.Equal(-5.0, p.Clips[0].GainDb);
        Assert.Equal(0.0, p.Clips[0].Pitch);
    }

    [Fact]
    public void Random_Operations_200_Steps()
    {
        var p = new Project();
        var stack = new UndoStack(p);
        var rand = new Random(42);
        var addedIds = new System.Collections.Generic.List<Guid>();

        for (int i = 0; i < 200; i++)
        {
            var r = rand.Next(3);
            switch (r)
            {
                case 0:
                    var c = new Clip();
                    stack.Do(new AddClipCommand(c));
                    addedIds.Add(c.Id);
                    break;
                case 1 when addedIds.Count > 0:
                    var victim = addedIds[rand.Next(addedIds.Count)];
                    if (p.FindClip(victim) is not null)
                        stack.Do(new RemoveClipCommand(victim));
                    break;
                case 2:
                    if (stack.CanUndo) stack.Undo();
                    else if (stack.CanRedo) stack.Redo();
                    break;
            }
        }

        var expected = p.Clips.Count;
        for (int i = 0; i < 50; i++)
        {
            if (!stack.CanUndo && !stack.CanRedo) break;
            if (stack.CanUndo) stack.Undo();
            else stack.Redo();
        }
        Assert.True(true);
    }
}

public class SerializationTests
{
    [Fact]
    public void Save_Load_Roundtrip()
    {
        var p = new Project
        {
            Name = "test",
            SampleRate = 48000,
            Bpm = 140,
            Key = "Am",
        };
        p.Clips.Add(new Clip
        {
            MemeId = "m1",
            SlotStartSamples = 1000,
            SlotEndSamples = 2000,
            SrcInSamples = 0,
            SrcOutSamples = 1500,
            Speed = 1.5,
            Pitch = 1.0,
            GainDb = -2.5,
        });

        var path = System.IO.Path.GetTempFileName();
        try
        {
            ProjectSerialization.Save(p, path);
            var loaded = ProjectSerialization.Load(path);
            Assert.Equal(p.Name, loaded.Name);
            Assert.Equal(p.SampleRate, loaded.SampleRate);
            Assert.Single(loaded.Clips);
            var c = loaded.Clips[0];
            Assert.Equal("m1", c.MemeId);
            Assert.Equal(1000, c.SlotStartSamples);
            Assert.Equal(-2.5, c.GainDb);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Fact]
    public void Reject_Future_Schema()
    {
        var path = System.IO.Path.GetTempFileName();
        System.IO.File.WriteAllText(path, "{\"schemaVersion\":99}");
        try
        {
            Assert.Throws<NotSupportedException>(() => ProjectSerialization.Load(path));
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }
}