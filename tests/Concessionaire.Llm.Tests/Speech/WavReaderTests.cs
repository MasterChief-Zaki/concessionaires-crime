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
    private static readonly byte[] PcmGuid = [0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x10, 0x00, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71];
    private static readonly byte[] NotPcmGuid = [0x01, 0x00, 0x00, 0x00, 0x2E, 0x6F, 0x10, 0x00, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71];
    private static readonly byte[] FloatGuid = [0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x10, 0x00, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71];

    /// <summary>A RIFF WAVE file from raw chunks, each padded to an even length as RIFF requires.</summary>
    private static byte[] Riff(params (string Id, byte[] Body)[] chunks)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII);
        writer.Write("RIFF"u8);
        writer.Write(0);
        writer.Write("WAVE"u8);
        foreach (var (id, body) in chunks)
        {
            writer.Write(Encoding.ASCII.GetBytes(id));
            writer.Write(body.Length);
            writer.Write(body);
            if (body.Length % 2 == 1)
            {
                writer.Write((byte)0);
            }
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static byte[] Fmt(int sampleRate, short channels = 1, byte[]? subFormat = null)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(subFormat is null ? (short)1 : unchecked((short)0xFFFE));
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * 2);
        writer.Write((short)(channels * 2));
        writer.Write((short)16);
        if (subFormat is not null)
        {
            writer.Write((short)22);
            writer.Write((short)16);
            writer.Write(channels == 1 ? 4 : 3);
            writer.Write(subFormat);
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static byte[] Pcm(params short[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    [Fact]
    public void WavReader_reads_extensible_pcm_and_rejects_extensible_float()
    {
        var audio = WavReader.Read(Riff(("fmt ", Fmt(48000, subFormat: PcmGuid)), ("data", Pcm(7, -7))));

        Assert.Equal(48000, audio.SampleRate);
        Assert.Equal(new short[] { 7, -7 }, audio.Pcm);
        Assert.Throws<FormatException>(() => WavReader.Read(Riff(("fmt ", Fmt(48000, subFormat: FloatGuid)), ("data", Pcm(7, -7)))));
        Assert.Throws<FormatException>(() => WavReader.Read(Riff(("fmt ", Fmt(48000, subFormat: NotPcmGuid)), ("data", Pcm(7, -7)))));
    }

    [Fact]
    public void WavReader_skips_odd_sized_chunks_with_their_pad_byte()
    {
        var audio = WavReader.Read(Riff(("LIST", [1, 2, 3]), ("fmt ", Fmt(24000)), ("junk", [9]), ("data", Pcm(11, 12, 13))));

        Assert.Equal(new short[] { 11, 12, 13 }, audio.Pcm);
    }

    [Fact]
    public void WavReader_reads_empty_data_followed_by_a_chunk_as_empty()
    {
        var audio = WavReader.Read(Riff(("fmt ", Fmt(24000)), ("data", []), ("LIST", [1, 2, 3, 4])));

        Assert.Empty(audio.Pcm);
    }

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
