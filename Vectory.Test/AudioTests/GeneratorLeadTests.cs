using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Adelanto del sonido sobre el reproductor: solo se rellena hasta el adelanto, no el búfer entero
public class GeneratorLeadTests
{
    [Fact]
    public void An_empty_buffer_is_filled_up_to_the_lead_not_to_its_capacity()
    {
        // 8191 libres (búfer de 0,1 s a 44,1 kHz) y 40 ms de adelanto: 1764 muestras → 7 trozos de 256, no 31
        int lead = GeneratorLead.Frames(0.04f, 44100f, 256);
        Assert.Equal(1764, lead);
        Assert.Equal(7, GeneratorLead.Chunks(8191, 8191, lead, 256));
    }

    [Fact]
    public void Only_what_was_played_is_topped_up()
    {
        // En cola 1792 (lleno hasta el adelanto): nada; tras un frame de 735 muestras, 3 trozos
        Assert.Equal(0, GeneratorLead.Chunks(8191, 8191 - 1792, 1764, 256));
        Assert.Equal(3, GeneratorLead.Chunks(8191, 8191 - 1792 + 735, 1764, 256));
    }

    [Fact]
    public void It_never_pushes_more_than_fits_and_the_lead_is_at_least_one_chunk()
    {
        Assert.Equal(2, GeneratorLead.Chunks(8191, 600, 20000, 256));
        Assert.Equal(256, GeneratorLead.Frames(0f, 44100f, 256));
        Assert.Equal(0, GeneratorLead.Chunks(8191, 8191, 1764, 0));
    }
}
