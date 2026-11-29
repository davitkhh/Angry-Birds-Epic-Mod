using System;
using System.Collections.Generic;
using UnityEngine;

// Separate music and sound settings: each channel (SoundManager channel 0 = music, 1 = sound effects) has its own mute
// (PlayerData.IsMusicMuted / IsSoundMuted, synced to the SoundManager's mute reasons as before) and its own volume
// (0..1, device setting: player prefs keys "music_volume" / "sound_volume", default 1). The UI is AudioVolumePopup.
//
// How the volume reaches the speakers:
//   - Sounds started by Sound.Start on an AudioSource that sits alone on its GameObject (the Root scene's
//     1_Audio_Music_Primary, 2_Audio_Music_Secondary, 3_Audio_Sound_Primary, character sources) get an
//     AudioChannelGain filter: it scales the source's output after AudioSource.volume, so the many fades that read
//     and restore AudioSource.volume (SoundManager.FadeMusic/FadeOut/FadeIn, WorldMapStateMgr, WorldMapAreaMusic's
//     title fade...) keep working untouched and a slider change is heard at once, even mid-song.
//   - Everything else multiplies its own volume by Get(channel): sources sharing a GameObject (a filter there would
//     not be per-source) and the players that compute their volume every frame (WorldMapAreaMusic, BirdUnlockSequence,
//     ScytheBells, NGUITools.PlaySound - whose source sits on the AudioListener, where a filter would scale everything).
public static class AudioVolume
{
	public const int MusicChannel = 0;

	public const int SoundChannel = 1;

	private static readonly string[] PrefsKeys = { "music_volume", "sound_volume" };

	private static readonly string[] MuteReasons = { "Data.IsMusicMuted", "Data.IsSoundMuted" };

	// -1 = not read from the prefs yet. Read by AudioChannelGain on the audio thread (a float write is atomic).
	private static readonly float[] s_Volume = { -1f, -1f };

	// Raised on any volume or mute change made through this class.
	public static event Action Changed;

	public static bool IsChannel(int channel)
	{
		return channel == MusicChannel || channel == SoundChannel;
	}

	public static float Get(int channel)
	{
		if (!IsChannel(channel))
		{
			return 1f;
		}
		if (s_Volume[channel] < 0f)
		{
			var prefs = DIContainerInfrastructure.GetPlayerPrefsService();
			s_Volume[channel] = Mathf.Clamp01(prefs != null ? prefs.GetFloat(PrefsKeys[channel], 1f) : 1f);
		}
		return s_Volume[channel];
	}

	// save = false while a slider is being dragged; Save() once it is let go.
	public static void Set(int channel, float volume, bool save = true)
	{
		if (!IsChannel(channel))
		{
			return;
		}
		s_Volume[channel] = Mathf.Clamp01(volume);
		if (save)
		{
			Save(channel);
		}
		RaiseChanged();
	}

	public static void Save(int channel)
	{
		var prefs = DIContainerInfrastructure.GetPlayerPrefsService();
		if (prefs != null && IsChannel(channel))
		{
			prefs.SetFloat(PrefsKeys[channel], Get(channel));
		}
	}

	// Audio thread: no prefs access, the cached value only (Sound.Start reads it on the main thread first).
	public static float Gain(int channel)
	{
		if (!IsChannel(channel))
		{
			return 1f;
		}
		var volume = s_Volume[channel];
		return volume < 0f ? 1f : volume;
	}

	public static bool IsMuted(int channel)
	{
		var player = DIContainerInfrastructure.GetCurrentPlayer();
		if (player == null || player.Data == null)
		{
			return false;
		}
		return channel == MusicChannel ? player.Data.IsMusicMuted : player.Data.IsSoundMuted;
	}

	public static void SetMuted(int channel, bool muted)
	{
		var player = DIContainerInfrastructure.GetCurrentPlayer();
		if (!IsChannel(channel) || player == null || player.Data == null)
		{
			return;
		}
		if (channel == MusicChannel)
		{
			player.Data.IsMusicMuted = muted;
		}
		else
		{
			player.Data.IsSoundMuted = muted;
			var prefs = DIContainerInfrastructure.GetPlayerPrefsService();
			if (prefs != null)
			{
				prefs.SetInt("audio_mute", muted ? 1 : 0);
			}
		}
		var audio = DIContainerInfrastructure.AudioManager;
		if (audio != null)
		{
			if (muted)
			{
				audio.AddMuteReason(channel, MuteReasons[channel]);
			}
			else
			{
				audio.RemoveMuteReason(channel, MuteReasons[channel]);
			}
		}
		player.SavePlayerData();
		RaiseChanged();
	}

	// What the buttons show: "off" when muted or turned all the way down.
	public static bool IsSilent(int channel)
	{
		return IsMuted(channel) || Get(channel) <= 0.001f;
	}

	private static void RaiseChanged()
	{
		if (Changed != null)
		{
			Changed();
		}
	}
}

// Scales an AudioSource's output by its channel's volume (see AudioVolume). Only on GameObjects with exactly one
// AudioSource and no AudioListener (with a listener the filter would scale the whole mix).
[DisallowMultipleComponent]
public class AudioChannelGain : MonoBehaviour
{
	private volatile int m_Channel;

	private static readonly List<AudioSource> s_Sources = new List<AudioSource>();

	private void OnAudioFilterRead(float[] data, int channels)
	{
		var gain = AudioVolume.Gain(m_Channel);
		if (gain >= 0.999f)
		{
			return;
		}
		for (var i = 0; i < data.Length; i++)
		{
			data[i] *= gain;
		}
	}

	// True when the channel's volume is applied by a filter on the source (the caller then must not scale the
	// source's volume as well); false when the caller has to multiply by AudioVolume.Get itself.
	public static bool Attach(AudioSource source, int channel)
	{
		if (source == null || !AudioVolume.IsChannel(channel))
		{
			return false;
		}
		AudioVolume.Get(channel); // load the setting on the main thread before the audio thread reads it
		var go = source.gameObject;
		var gain = go.GetComponent<AudioChannelGain>();
		if (gain == null)
		{
			if (go.GetComponent<AudioListener>() != null)
			{
				return false;
			}
			go.GetComponents(s_Sources);
			var alone = s_Sources.Count == 1;
			s_Sources.Clear();
			if (!alone)
			{
				return false;
			}
			gain = go.AddComponent<AudioChannelGain>();
		}
		gain.m_Channel = channel;
		return true;
	}
}
