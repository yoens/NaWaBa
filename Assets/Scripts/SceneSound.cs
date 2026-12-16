using UnityEngine;

// A moving emitter renewed by the gameplay tick. A paused stage or a despawned
// owner silences its bed without coupling the stage clocks to the audio system.
public sealed class SceneSound : MonoBehaviour
{
    private AudioSource voice;
    private float lastTick;
    private string playing;

    internal static void Sustain(ref SceneSound sound, Transform owner, string cue, float volume, bool spatial = true, float range = 26f)
    {
        if (sound == null)
        {
            var child = new GameObject(cue);
            child.transform.SetParent(owner, false);
            sound = child.AddComponent<SceneSound>();
            var source = sound.voice = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = spatial ? 1f : 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 3f;
            source.maxDistance = range;
            source.dopplerLevel = 0f;
        }
        sound.lastTick = Time.unscaledTime;
        if (sound.playing != cue)
        {
            sound.voice.Stop();
            sound.playing = cue;
            sound.voice.clip = NaWaBaAudio.SceneClip(cue);
        }
        sound.voice.volume = volume * NaWaBaAudio.MasterVolume * NaWaBaAudio.SfxVolume;
        if (!sound.voice.isPlaying && sound.voice.clip != null) sound.voice.Play();
    }

    internal void Silence()
    {
        if (voice != null) voice.Stop();
    }

    private void LateUpdate()
    {
        if (voice.isPlaying && Time.unscaledTime - lastTick > .08f) Silence();
    }
}
