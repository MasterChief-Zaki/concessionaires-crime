using System;
using System.Buffers.Binary;
using Concessionaire.Core.Voice;

namespace Concessionaire.Llm.Speech;

/// <summary>Reads 16-bit PCM RIFF WAVE audio, downmixing stereo to mono.</summary>
public static class WavReader
{
    private const ushort FormatPcm = 1;
    private const ushort FormatExtensible = 0xFFFE;

    /// <summary>KSDATAFORMAT_SUBTYPE_PCM, 00000001-0000-0010-8000-00aa00389b71, as stored in the file.</summary>
    private static ReadOnlySpan<byte> PcmSubFormat => [0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x10, 0x00, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71];

    /// <exception cref="FormatException">Not a RIFF WAVE file, or not 16-bit PCM in one or two channels.</exception>
    public static SpeechAudio Read(ReadOnlySpan<byte> wav)
    {
        if (wav.Length < 12 || !wav[..4].SequenceEqual("RIFF"u8) || !wav.Slice(8, 4).SequenceEqual("WAVE"u8))
        {
            throw new FormatException("Not a RIFF WAVE file.");
        }

        int channels = 0, sampleRate = 0;
        var position = 12;
        while (position + 8 <= wav.Length)
        {
            var id = wav.Slice(position, 4);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(wav.Slice(position + 4, 4));
            var body = position + 8;
            var remaining = wav.Length - body;
            if (id.SequenceEqual("fmt "u8))
            {
                if (size < 16 || size > remaining)
                {
                    throw new FormatException("The WAVE format chunk is truncated.");
                }

                var fmt = wav.Slice(body, (int)size);
                var format = BinaryPrimitives.ReadUInt16LittleEndian(fmt);
                if (format == FormatExtensible)
                {
                    if (size < 40 || !fmt.Slice(24, 16).SequenceEqual(PcmSubFormat))
                    {
                        throw new FormatException("Unsupported WAVE audio: an extensible format whose subformat is not PCM.");
                    }

                    format = FormatPcm;
                }

                channels = BinaryPrimitives.ReadUInt16LittleEndian(fmt[2..]);
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(fmt[4..]);
                var bits = BinaryPrimitives.ReadUInt16LittleEndian(fmt[14..]);
                if (format != FormatPcm || bits != 16 || channels is < 1 or > 2 || sampleRate <= 0)
                {
                    throw new FormatException($"Unsupported WAVE audio: format {format}, {bits}-bit, {channels} channels; expected 16-bit PCM mono or stereo.");
                }
            }
            else if (id.SequenceEqual("data"u8))
            {
                if (channels == 0)
                {
                    throw new FormatException("The WAVE data chunk comes before its format chunk.");
                }

                // A streamed WAVE (e.g. written to stdout) cannot seek back to fill in its size, so it reads to the end.
                // Size 0 counts as streamed only when no further chunk follows; otherwise the data chunk is empty.
                var streamed = size > remaining || (size == 0 && !IsChunkHeader(wav, body));
                var length = streamed ? remaining : (int)size;
                return new SpeechAudio(Samples(wav.Slice(body, length), channels), sampleRate);
            }

            if (size > remaining)
            {
                break;
            }

            position = body + (int)size + (int)(size & 1);
        }

        throw new FormatException("The WAVE file has no audio data.");
    }

    private static bool IsChunkHeader(ReadOnlySpan<byte> wav, int position)
    {
        if (position + 8 > wav.Length)
        {
            return false;
        }

        foreach (var b in wav.Slice(position, 4))
        {
            if (b is < 0x20 or > 0x7E)
            {
                return false;
            }
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(wav.Slice(position + 4, 4)) <= (uint)(wav.Length - position - 8);
    }

    private static short[] Samples(ReadOnlySpan<byte> data, int channels)
    {
        var frameBytes = 2 * channels;
        var pcm = new short[data.Length / frameBytes];
        for (var i = 0; i < pcm.Length; i++)
        {
            var frame = data.Slice(i * frameBytes, frameBytes);
            pcm[i] = channels == 1
                ? BinaryPrimitives.ReadInt16LittleEndian(frame)
                : (short)((BinaryPrimitives.ReadInt16LittleEndian(frame) + BinaryPrimitives.ReadInt16LittleEndian(frame[2..])) / 2);
        }

        return pcm;
    }
}
