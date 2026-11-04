using System;
using System.IO;

namespace QuickAudioSwitcher.Core.Services;

/// <summary>
/// Pre-synthesizes in-memory 16-bit mono 44.1 kHz PCM WAV buffers with cosine smoothing windows.
/// Execution time &lt; 0.2 ms; RAM &lt; 20 KB.
/// </summary>
public static class AudioToneSynthesizer
{
    public const int DefaultSampleRate = 44100;

    /// <summary>
    /// Synthesizes an 80 ms dual-tone WAV buffer with raised-cosine (Hann) smoothing windows per tone.
    /// </summary>
    public static byte[] GenerateDualToneWav(
        double freq1,
        double freq2,
        int durationMs1 = 40,
        int durationMs2 = 40,
        int sampleRate = DefaultSampleRate,
        short peakAmplitude = 14000)
    {
        int samples1 = (sampleRate * durationMs1) / 1000;
        int samples2 = (sampleRate * durationMs2) / 1000;
        int totalSamples = samples1 + samples2;
        short[] pcm = new short[totalSamples];

        // Segment 1: Tone 1 with Hann window
        for (int i = 0; i < samples1; i++)
        {
            double t = (double)i / sampleRate;
            double window = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / samples1));
            pcm[i] = (short)(Math.Sin(2.0 * Math.PI * freq1 * t) * window * peakAmplitude);
        }

        // Segment 2: Tone 2 with Hann window
        for (int i = 0; i < samples2; i++)
        {
            double t = (double)i / sampleRate;
            double window = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / samples2));
            pcm[samples1 + i] = (short)(Math.Sin(2.0 * Math.PI * freq2 * t) * window * peakAmplitude);
        }

        return EncodeWav(pcm, sampleRate);
    }

    /// <summary>
    /// Synthesizes a 30 ms decaying tone WAV buffer emulating a tactile mechanical click.
    /// </summary>
    public static byte[] GenerateDecayingToneWav(
        double freq = 1000.0,
        int durationMs = 30,
        int sampleRate = DefaultSampleRate,
        short peakAmplitude = 12000,
        double decayRate = 5.0)
    {
        int totalSamples = (sampleRate * durationMs) / 1000;
        short[] pcm = new short[totalSamples];

        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / sampleRate;
            double decay = Math.Exp(-decayRate * t * 1000.0 / durationMs);
            pcm[i] = (short)(Math.Sin(2.0 * Math.PI * freq * t) * decay * peakAmplitude);
        }

        return EncodeWav(pcm, sampleRate);
    }

    /// <summary>
    /// Encodes 16-bit mono PCM samples into a standard 44-byte RIFF/WAVE header and byte array.
    /// </summary>
    public static byte[] EncodeWav(short[] pcm, int sampleRate)
    {
        int subChunk2Size = pcm.Length * sizeof(short);
        byte[] buffer = new byte[44 + subChunk2Size];
        using var ms = new MemoryStream(buffer);
        using var bw = new BinaryWriter(ms);

        // RIFF chunk descriptor
        bw.Write("RIFF"u8);
        bw.Write(36 + subChunk2Size); // ChunkSize
        bw.Write("WAVE"u8);

        // "fmt " sub-chunk
        bw.Write("fmt "u8);
        bw.Write(16);             // Subchunk1Size (16 for PCM)
        bw.Write((short)1);        // AudioFormat (1 = PCM)
        bw.Write((short)1);        // NumChannels (1 = Mono)
        bw.Write(sampleRate);     // SampleRate
        bw.Write(sampleRate * 2); // ByteRate (SampleRate * NumChannels * BitsPerSample/8)
        bw.Write((short)2);        // BlockAlign (NumChannels * BitsPerSample/8)
        bw.Write((short)16);       // BitsPerSample

        // "data" sub-chunk
        bw.Write("data"u8);
        bw.Write(subChunk2Size);

        for (int i = 0; i < pcm.Length; i++)
        {
            bw.Write(pcm[i]);
        }

        return buffer;
    }
}
