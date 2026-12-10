using System.Collections.Generic;
using UnityEngine;

// Combatant Forge sprite changes ("Forge_SpriteChange" effects, Tools/CombatantForge): when the effect plays, one of
// the character's slots shows another of its art layers (texture <stem>__Swap_<layer uid><suffix>) or nothing, for
// Settings.spriteDur seconds (0 = for the rest of the battle), then its usual texture again. Several changes on one
// slot: the one that started last shows while it runs. Lives on the character's CharacterAssetController.
public class ForgeSpriteChange : MonoBehaviour
{
	public const string Hidden = "__hidden";

	private class Running
	{
		public string slot;

		public string to;

		public float start;

		public float until;
	}

	private CharacterAssetController m_Asset;

	private readonly List<Running> m_Running = new List<Running>();

	// slot -> what it shows now (a layer uid or Hidden); a slot not here shows its usual texture
	private readonly Dictionary<string, string> m_Shown = new Dictionary<string, string>();

	// bones showing a swapped texture right now
	private readonly HashSet<string> m_Textured = new HashSet<string>();

	public static void Play(CharacterControllerBattleGroundBase character, ForgeEffectExtras.Settings s)
	{
		if (character == null || character.m_AssetController == null || s == null || string.IsNullOrEmpty(s.spriteSlot))
		{
			return;
		}
		var asset = character.m_AssetController;
		var change = asset.GetComponent<ForgeSpriteChange>();
		if (change == null)
		{
			change = asset.gameObject.AddComponent<ForgeSpriteChange>();
		}
		change.m_Asset = asset;
		var now = Time.time;
		change.m_Running.Add(new Running
		{
			slot = s.spriteSlot,
			to = string.IsNullOrEmpty(s.spriteTo) ? Hidden : s.spriteTo,
			start = now,
			until = s.spriteDur > 0f ? now + s.spriteDur : float.PositiveInfinity
		});
		change.Refresh();
	}

	private void Update()
	{
		if (m_Running.Count > 0 || m_Shown.Count > 0)
		{
			Refresh();
		}
	}

	private void Refresh()
	{
		if (m_Asset == null)
		{
			return;
		}
		var now = Time.time;
		m_Running.RemoveAll(r => r.until <= now);
		var slots = new HashSet<string>(m_Shown.Keys);
		foreach (var r in m_Running)
		{
			slots.Add(r.slot);
		}
		foreach (var slot in slots)
		{
			Running latest = null;
			foreach (var r in m_Running)
			{
				if (r.slot == slot && (latest == null || r.start >= latest.start))
				{
					latest = r;
				}
			}
			var want = latest != null ? latest.to : null;
			string had;
			m_Shown.TryGetValue(slot, out had);
			if (want == had)
			{
				continue;
			}
			Apply(slot, want, had);
			if (want == null)
			{
				m_Shown.Remove(slot);
			}
			else
			{
				m_Shown[slot] = want;
			}
		}
	}

	private void Apply(string slot, string want, string had)
	{
		foreach (var bone in m_Asset.ForgeSlotBones(slot))
		{
			if (string.IsNullOrEmpty(m_Asset.ShownTexture(bone)))
			{
				continue;  // not drawn by the Forge slot (no texture of its own): left alone
			}
			if (want == Hidden)
			{
				m_Asset.ForgeHideBone(bone, true);
				continue;
			}
			if (had == Hidden)
			{
				m_Asset.ForgeHideBone(bone, false);
			}
			if (want == null)
			{
				if (m_Textured.Remove(bone))
				{
					m_Asset.ForgeShowTexture(bone, null);
				}
				continue;
			}
			var texture = m_Asset.ForgeSwapTexture(bone, want);
			if (texture != null)
			{
				m_Asset.ForgeShowTexture(bone, texture);
				m_Textured.Add(bone);
			}
			else if (m_Textured.Remove(bone))
			{
				m_Asset.ForgeShowTexture(bone, null);
			}
		}
	}
}
