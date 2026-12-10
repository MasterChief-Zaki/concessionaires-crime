using System;
using System.IO;
using System.Text;
using Concessionaire.Llm.Speech;
using Xunit;

namespace Concessionaire.Llm.Tests.Speech;

internal static class TestWav
{
    /// <summary>A RIFF WAVE file of interleaved 16-bit samples (or a different format tag for rejection tests).</summary>
    public static byte[] Build(short[] samples, int sampleRate, int channels = 1, short format = 1, short bits = 16, uint? dataSize = null)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII);
        var data = samples.Length * 2;
        writer.Write("RIFF"u8);
        writer.Write(36 + data);
        writer.Write("WAVE"u8);
        writer.Write("LIST"u8);
        writer.Write(4);
        writer.Write("INFO"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write(format);
        writer.Write((short)channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * bits / 8);
        writer.Write((short)(channels * bits / 8));
        writer.Write(bits);
        writer.Write("data"u8);
        writer.Write(dataSize ?? (uint)data);
        foreach (var sample in samples)
        {
            writer.Write(sample);
        }

        writer.Flush();
        return stream.ToArray();
    }
}

public class WavReaderTests
{
    [Fact]
    public void WavReader_reads_24k_mono()
    {
        short[] samples = [0, 1000, -1000, short.MaxValue, short.MinValue, 42];

        var audio = WavReader.Read(TestWav.Build(samples, 24000));

        Assert.Equal(24000, audio.SampleRate);
        Assert.Equal(samples, audio.Pcm);
        Assert.Equal(samples.Length / 24000.0, audio.Seconds, 9);
    }

    [Fact]
    public void WavReader_downmixes_stereo()
    {
        var audio = WavReader.Read(TestWav.Build([100, 300, -200, -400], 22050, channels: 2));

        Assert.Equal(22050, audio.SampleRate);
        Assert.Equal(new short[] { 200, -300 }, audio.Pcm);
    }

    [Fact]
    public void WavReader_reads_streamed_wav_with_unknown_data_size()
    {
        var audio = WavReader.Read(TestWav.Build([1, 2, 3], 22050, dataSize: 0xFFFFFFFF));

        Assert.Equal(new short[] { 1, 2, 3 }, audio.Pcm);
    }

    [Fact]
    public void WavReader_rejects_non_pcm()
    {
        Assert.Throws<FormatException>(() => WavReader.Read(TestWav.Build([1, 2], 24000, format: 3)));
        Assert.Throws<FormatException>(() => WavReader.Read(TestWav.Build([1, 2], 24000, bits: 8)));
        Assert.Throws<FormatException>(() => WavReader.Read("not a wave file at all"u8));
        Assert.Throws<FormatException>(() => WavReader.Read(ReadOnlySpan<byte>.Empty));
    }
}
