using UnityEngine;

// The Popcorn skill's pop (Resources/Sound/SkillFX/6_Spells/skill_spell_popcorn1-5): one of them at random, each play
// varied on its own: pitch and volume +-15%, speed +-40%. Speed and pitch are separate: the clip is time-stretched
// (overlap-add of Hann-windowed grains, which keeps its pitch) to length x pitch / speed, then played at that pitch,
// so it lasts length / speed and sounds pitch higher. The clips must be imported Decompress On Load (their metas) so
// their samples can be read. Volume follows the player's sound volume and mute (AudioVolume).
public static class PopcornSound
{
	public const string ClipPath = "Sound/SkillFX/6_Spells/skill_spell_popcorn";

	public const int ClipCount = 5;

	public const float BaseVolume = 0.85f;

	public const float PitchRange = 0.15f;

	public const float VolumeRange = 0.15f;

	public const float SpeedRange = 0.4f;

	// grain length in seconds (about 23 ms at 44.1 kHz); grains overlap by half
	private const float GrainSeconds = 0.023f;

	private class Source
	{
		public AudioClip Clip;

		public float[] Samples;

		public int Channels;

		public int Frames;
	}

	private static Source[] s_Sources;

	public static void Play()
	{
		try
		{
			if (AudioVolume.IsSilent(AudioVolume.SoundChannel))
			{
				return;
			}
			var source = Pick();
			if (source == null)
			{
				return;
			}
			var pitch = 1f + Random.Range(-PitchRange, PitchRange);
			var speed = 1f + Random.Range(-SpeedRange, SpeedRange);
			var volume = BaseVolume * (1f + Random.Range(-VolumeRange, VolumeRange));
			var go = new GameObject("PopcornSound");
			var player = go.AddComponent<AudioSource>();
			player.playOnAwake = false;
			player.spatialBlend = 0f;
			player.volume = Mathf.Clamp01(volume * AudioVolume.Get(AudioVolume.SoundChannel));
			player.pitch = pitch;
			AudioClip clip = null;
			if (source.Samples != null)
			{
				clip = Stretch(source, pitch / speed);
			}
			if (clip != null)
			{
				player.clip = clip;
				player.Play();
				Object.Destroy(go, clip.length / pitch + 0.1f);
				go.AddComponent<PopcornSoundCleanup>().Clip = clip;
			}
			else
			{
				// samples unreadable: speed and pitch together
				player.pitch = speed;
				player.PlayOneShot(source.Clip);
				Object.Destroy(go, source.Clip.length / speed + 0.1f);
			}
		}
		catch (System.Exception ex)
		{
			DebugLog.Error("PopcornSound: " + ex);
		}
	}

	private static Source Pick()
	{
		if (s_Sources == null)
		{
			s_Sources = new Source[ClipCount];
			for (var i = 0; i < ClipCount; i++)
			{
				var clip = Resources.Load<AudioClip>(ClipPath + (i + 1));
				if (clip == null)
				{
					continue;
				}
				var s = new Source { Clip = clip, Channels = Mathf.Max(1, clip.channels), Frames = clip.samples };
				if (clip.loadState != AudioDataLoadState.Loaded)
				{
					clip.LoadAudioData();
				}
				var data = new float[s.Frames * s.Channels];
				if (s.Frames > 0 && clip.GetData(data, 0))
				{
					s.Samples = data;
				}
				s_Sources[i] = s;
			}
		}
		var start = Random.Range(0, ClipCount);
		for (var k = 0; k < ClipCount; k++)
		{
			var s = s_Sources[(start + k) % ClipCount];
			if (s != null)
			{
				return s;
			}
		}
		return null;
	}

	// The clip ratio x as long with the same pitch: Hann grains read every hop / ratio, written every hop.
	private static AudioClip Stretch(Source s, float ratio)
	{
		var ch = s.Channels;
		var rate = s.Clip.frequency;
		var grain = Mathf.Max(16, Mathf.RoundToInt(GrainSeconds * rate));
		var hop = grain / 2;
		var outFrames = Mathf.Max(1, Mathf.CeilToInt(s.Frames * ratio));
		var output = new float[outFrames * ch];
		var weight = new float[outFrames];
		var window = new float[grain];
		for (var j = 0; j < grain; j++)
		{
			window[j] = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * j / grain);
		}
		for (var outPos = -hop; outPos < outFrames; outPos += hop)
		{
			var inPos = Mathf.RoundToInt(outPos / ratio);
			for (var j = 0; j < grain; j++)
			{
				var o = outPos + j;
				var i = inPos + j;
				if (o < 0 || o >= outFrames || i < 0 || i >= s.Frames)
				{
					continue;
				}
				var w = window[j];
				weight[o] += w;
				for (var c = 0; c < ch; c++)
				{
					output[o * ch + c] += s.Samples[i * ch + c] * w;
				}
			}
		}
		for (var o = 0; o < outFrames; o++)
		{
			var w = weight[o];
			if (w > 1e-3f)
			{
				for (var c = 0; c < ch; c++)
				{
					output[o * ch + c] /= w;
				}
			}
		}
		var clip = AudioClip.Create("PopcornPop", outFrames, ch, rate, false);
		clip.SetData(output, 0);
		return clip;
	}
}

// Frees a stretched pop's clip with its player.
public class PopcornSoundCleanup : MonoBehaviour
{
	public AudioClip Clip;

	private void OnDestroy()
	{
		if (Clip != null)
		{
			Destroy(Clip);
		}
	}
}
