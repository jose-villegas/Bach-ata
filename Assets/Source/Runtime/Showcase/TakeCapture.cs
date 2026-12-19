using System;
using System.IO;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace LunarDeploy.Showcase
{
    /// <summary>
    /// A filmed take's frames and sound: each frame as a PNG and the game's own mix as a WAV, in step
    /// at a fixed frame rate however slow the capture. The directors (<see cref="ShowcaseDirector"/>,
    /// <see cref="WormShotDirector"/>) stage the scene; this writes it down.
    /// </summary>
    internal sealed class TakeCapture : IDisposable
    {
        internal const int FrameRate = 60;
        private const string SuperSizeArgument = "-showcaseSuperSize";

        private readonly string folder;
        private readonly int superSize;
        private readonly int channels;
        private WavWriter audio;
        private NativeArray<float> samples;

        internal int Frames { get; private set; }

        /// <summary>Starts taking the mix; frames come with <see cref="Frame"/>.</summary>
        internal TakeCapture(string folder)
        {
            this.folder = folder;
            superSize = int.TryParse(Argument(SuperSizeArgument, "1"), out var size) ? size : 1;
            channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
            audio = new WavWriter(Path.Combine(folder, "audio.wav"), AudioSettings.outputSampleRate, channels);
            samples = new NativeArray<float>(AudioSettings.outputSampleRate * channels, Allocator.Persistent);
            AudioRenderer.Start();
        }

        // Safe to call twice: at the end of the take, and again when its director is destroyed.
        public void Dispose()
        {
            if (samples.IsCreated)
            {
                AudioRenderer.Stop();
                samples.Dispose();
            }

            audio?.Dispose();
            audio = null;
        }

        /// <summary>
        /// Game time advances a fixed step per frame, so a slow capture still plays back at full
        /// speed; a player pauses without focus (the shipped setting), and a take must not.
        /// </summary>
        internal static void Prepare()
        {
            Time.captureFramerate = FrameRate;
            Application.runInBackground = true;
        }

        /// <summary>The value after a command-line flag, else <paramref name="fallback"/>.</summary>
        internal static string Argument(string name, string fallback)
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length && !args[index + 1].StartsWith("-") ? args[index + 1] : fallback;
        }

        /// <summary>Whether the player was launched with <paramref name="flag"/>; never in the editor.</summary>
        internal static bool IsRequested(string flag)
        {
            return !Application.isEditor && Array.IndexOf(Environment.GetCommandLineArgs(), flag) >= 0;
        }

        /// <summary>
        /// This frame's share of the mix, rendered every frame so the renderer never falls behind, and
        /// written when <paramref name="keep"/> (the camera is rolling).
        /// </summary>
        internal void Listen(bool keep)
        {
            var count = math.min(AudioRenderer.GetSampleCountForCaptureFrame() * channels, samples.Length);
            var slice = samples.GetSubArray(0, count);
            AudioRenderer.Render(slice);
            if (keep)
            {
                audio.Write(slice);
            }
        }

        internal void Frame()
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, $"frame_{Frames++:D5}.png"), superSize);
        }
    }
}
