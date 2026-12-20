using System;
using System.IO;
using Unity.Collections;

namespace BachAta.Showcase
{
    /// <summary>Streams interleaved float samples to a 32-bit float WAV file; the sizes are patched on dispose.</summary>
    internal sealed class WavWriter : IDisposable
    {
        private const int HeaderBytes = 44;

        private readonly BinaryWriter writer;
        private readonly int channels;
        private long samples;

        internal WavWriter(string path, int sampleRate, int channels)
        {
            this.channels = channels;
            writer = new BinaryWriter(File.Create(path));
            WriteHeader(sampleRate);
        }

        public void Dispose()
        {
            var dataBytes = samples * sizeof(float);
            writer.Seek(4, SeekOrigin.Begin);
            writer.Write((uint)(HeaderBytes - 8 + dataBytes));
            writer.Seek(HeaderBytes - 4, SeekOrigin.Begin);
            writer.Write((uint)dataBytes);
            writer.Dispose();
        }

        internal void Write(NativeArray<float> buffer)
        {
            for (var i = 0; i < buffer.Length; i++)
            {
                writer.Write(buffer[i]);
            }

            samples += buffer.Length;
        }

        private void WriteHeader(int sampleRate)
        {
            const short floatFormat = 3;
            writer.Write("RIFF".ToCharArray());
            writer.Write(0u);
            writer.Write("WAVEfmt ".ToCharArray());
            writer.Write(16);
            writer.Write(floatFormat);
            writer.Write((short)channels);
            writer.Write(sampleRate);
            writer.Write(sampleRate * channels * sizeof(float));
            writer.Write((short)(channels * sizeof(float)));
            writer.Write((short)(8 * sizeof(float)));
            writer.Write("data".ToCharArray());
            writer.Write(0u);
        }
    }
}
