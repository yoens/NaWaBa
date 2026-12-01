using System;
using System.Threading;
using Unity.WebRTC;
using UnityEngine;

// Copies what the host hears (the AudioListener's final mix) into the room's AudioStreamTrack
// (NAWABA_SPEC_v9_Audio A1, A5). NaWaBaRoomVideoHub adds it to the active AudioListener's object
// and moves it when the scene (and so the listener) changes; only the current tap sends.
// It never changes the samples: the host's own sound stays exactly as it was. (Unity WebRTC's
// AudioStreamTrack(AudioListener) constructor clears the buffer after reading, which would mute
// the host, so the track is created empty and fed from here.)
[DisallowMultipleComponent]
[AddComponentMenu("")]
public sealed class NaWaBaAudioTap : MonoBehaviour
{
    private static readonly object Gate = new object();
    private static AudioStreamTrack target;      // guarded by Gate
    private static NaWaBaAudioTap current;       // the only tap that sends
    private static int sampleRate;
    private static long blocksSent;

    // Set (or clear with null) the track the mix goes to. Clearing waits for a running
    // OnAudioFilterRead to finish, so the track can be disposed right after.
    public static void SetTarget(AudioStreamTrack track)
    {
        lock (Gate) target = track;
    }

    public static void MakeCurrent(NaWaBaAudioTap tap)
    {
        sampleRate = AudioSettings.outputSampleRate;
        Volatile.Write(ref current, tap);
    }

    public static NaWaBaAudioTap Current => Volatile.Read(ref current);
    public static int SampleRate => sampleRate;

    // Audio blocks pushed into the track since the last call (0 = nothing is being sent).
    public static long TakeBlocksSent() => Interlocked.Exchange(ref blocksSent, 0);

    private void OnEnable() => AudioSettings.OnAudioConfigurationChanged += OnConfigurationChanged;

    private void OnDisable() => AudioSettings.OnAudioConfigurationChanged -= OnConfigurationChanged;

    private void OnDestroy()
    {
        if (Volatile.Read(ref current) == this) Volatile.Write(ref current, null);
    }

    private static void OnConfigurationChanged(bool deviceWasChanged) => sampleRate = AudioSettings.outputSampleRate;

    // Audio thread.
    private void OnAudioFilterRead(float[] data, int channels)
    {
        if (Volatile.Read(ref current) != this) return;
        int rate = sampleRate;
        if (data == null || data.Length == 0 || channels <= 0 || rate <= 0) return;
        lock (Gate)
        {
            if (target == null) return;
            try
            {
                target.SetData(data, channels, rate);
                Interlocked.Increment(ref blocksSent);
            }
            catch (Exception)
            {
                // Never let the guests' sound break the host's audio thread.
            }
        }
    }
}
