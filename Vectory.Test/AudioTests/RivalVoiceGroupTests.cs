using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Volumen de conjunto de los rivales y ralentí en segundo plano (ajuste de la etapa 4 de docs/sonido-3-motores-naves.md)
public class RivalVoiceGroupTests
{
    private const double Sr = 44100;

    [Fact]
    public void One_rival_alone_keeps_its_volume()
    {
        var group = new RivalVoiceGroup();
        int a = group.Register();
        group.Report(a, 1.7f);
        Assert.Equal(1f, group.Factor);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(7)]
    public void N_equal_rivals_sound_like_one(int n)
    {
        var group = new RivalVoiceGroup();
        for (int i = 0; i < n; i++)
            group.Report(group.Register(), 0.8f);
        Assert.Equal(1 / MathF.Sqrt(n), group.Factor, 5);
    }

    [Fact]
    public void Far_rivals_barely_lower_a_close_one()
    {
        var group = new RivalVoiceGroup();
        group.Report(group.Register(), RivalVoiceGroup.Weight(3f, 5f));
        for (int i = 0; i < 6; i++)
            group.Report(group.Register(), RivalVoiceGroup.Weight(150f, 5f));
        Assert.True(group.Factor > 0.99f);
    }

    [Fact]
    public void Off_with_no_rivals_or_when_disabled_it_is_one()
    {
        var group = new RivalVoiceGroup();
        Assert.Equal(1f, group.Factor);
        group.Report(group.Register(), 1f);
        group.Report(group.Register(), 1f);
        group.Enabled = false;
        Assert.Equal(1f, group.Factor);
    }

    [Fact]
    public void A_freed_slot_stops_counting_and_is_reused()
    {
        var group = new RivalVoiceGroup();
        int a = group.Register(), b = group.Register();
        group.Report(a, 1f);
        group.Report(b, 1f);
        group.Unregister(b);
        Assert.Equal(1f, group.Factor);
        Assert.Equal(b, group.Register());
    }

    [Fact]
    public void The_group_has_a_fixed_capacity()
    {
        var group = new RivalVoiceGroup();
        for (int i = 0; i < RivalVoiceGroup.Capacity; i++)
            Assert.Equal(i, group.Register());
        Assert.Equal(-1, group.Register());
        group.Report(-1, 5f);   // sin hueco: no cuenta ni rompe nada
    }

    [Theory]
    [InlineData(10f, 5f, 0.5f)]
    [InlineData(5f, 5f, 1f)]
    [InlineData(1f, 5f, 2f)]
    [InlineData(0f, 5f, 2f)]
    [InlineData(401f, 5f, 0f)]
    public void The_weight_is_reach_over_distance_up_to_6_db_and_zero_when_silent(float d, float reach, float w)
    {
        Assert.Equal(w, RivalVoiceGroup.Weight(d, reach), 5);
    }

    [Theory]
    [InlineData(0.0, 0.5)]
    [InlineData(0.15, 0.75)]
    [InlineData(0.3, 1.0)]
    [InlineData(1.0, 1.0)]
    public void An_idle_rival_sounds_in_the_background(double s, double expected)
    {
        Assert.Equal(expected, RivalEngineSynth.IdleGain(s, 0.5, 0.3), 6);
    }

    [Fact]
    public void The_group_factor_lowers_the_rival_output()
    {
        double full = Rms(1f), half = Rms(0.5f);
        Assert.InRange(20 * Math.Log10(half / full), -6.6, -5.4);
    }

    private static double Rms(float group)
    {
        var rival = new RivalEngineSynth(Sr, 7, 1.0, CoreCatalog.Blade)
        {
            SpeedRatio = 0.9f, Accelerate = true, Distance = 20f, Master = 0.3f, GroupTarget = group
        };
        var output = new float[(int)Sr];
        rival.Mix(output, output.Length);
        rival.Mix(output, output.Length);
        double sum = 0;
        foreach (float v in output)
        {
            Assert.False(float.IsNaN(v));
            sum += v * (double)v;
        }
        return Math.Sqrt(sum / output.Length);
    }
}
