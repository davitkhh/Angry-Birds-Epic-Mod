using System.Collections.Generic;
using UnityEngine;

// Shakes the battle camera (a Combatant Forge projectile's "Screen shake" component, ForgeProjectileRunner). It moves the
// same transform the game's Camera_Shake_* clips move (the "Animation" child of BattleMgrBase.m_CameraAnimationRoot), as
// an offset on top of whatever those clips set, so the two add up. Shakes in real seconds, like the Forge preview's.
public class ForgeCameraShake : MonoBehaviour
{
	private class Shake
	{
		public float start;
		public float strength;
		public float duration;
		public float freq;
		public string dir;
		public bool fade;
		public int seed;
		// a trail shake: held at full strength until it stops being refreshed (Hold), then dies away over its duration
		public float heldUntil = -1f;
	}

	private static ForgeCameraShake s_Instance;

	private readonly List<Shake> m_Shakes = new List<Shake>();
	private readonly Dictionary<long, Shake> m_Held = new Dictionary<long, Shake>();
	private Transform m_Target;
	private bool m_Applied;
	private Vector3 m_LastSet;
	private Vector3 m_Base;

	// A one-off shake: a hit, a bounce, a launch...
	public static void Play(float strength, float duration, float freq, string dir, bool fade, int seed)
	{
		var me = Get();
		if (me != null && strength > 0f)
		{
			me.m_Shakes.Add(new Shake { start = Time.unscaledTime, strength = strength, duration = Mathf.Max(0.01f, duration), freq = Mathf.Max(0.1f, freq), dir = dir, fade = fade, seed = seed });
		}
	}

	// A rumble that lasts while it is called every frame (key: which one), e.g. while what it trails behind is flying.
	public static void Hold(long key, float strength, float duration, float freq, string dir, bool fade, int seed)
	{
		var me = Get();
		if (me == null || strength <= 0f)
		{
			return;
		}
		Shake s;
		if (!me.m_Held.TryGetValue(key, out s) || !me.m_Shakes.Contains(s))
		{
			s = new Shake { start = Time.unscaledTime, strength = strength, duration = Mathf.Max(0.01f, duration), freq = Mathf.Max(0.1f, freq), dir = dir, fade = fade, seed = seed };
			me.m_Held[key] = s;
			me.m_Shakes.Add(s);
		}
		s.heldUntil = Time.unscaledTime;
	}

	private static ForgeCameraShake Get()
	{
		if (s_Instance != null)
		{
			return s_Instance;
		}
		var mgr = Object.FindObjectOfType<BattleMgrBase>();
		if (mgr == null || mgr.m_CameraAnimationRoot == null)
		{
			return null;
		}
		var root = mgr.m_CameraAnimationRoot.transform;
		var target = root.Find("Animation");
		if (target == null)
		{
			target = root;
		}
		s_Instance = target.gameObject.GetComponent<ForgeCameraShake>();
		if (s_Instance == null)
		{
			s_Instance = target.gameObject.AddComponent<ForgeCameraShake>();
		}
		s_Instance.m_Target = target;
		return s_Instance;
	}

	// The shake's offset now (battle units): a wave along its direction, full strength while held, then dying away.
	private static Vector2 Offset(Shake s, float now, out bool over)
	{
		var age = now - s.start;
		var released = s.heldUntil >= 0f ? s.heldUntil - s.start : 0f;
		var after = age - released;
		float env;
		if (after <= 0f)
		{
			env = 1f;
		}
		else if (after >= s.duration)
		{
			env = 0f;
		}
		else
		{
			env = s.fade ? 1f - after / s.duration : 1f;
		}
		// a held one is only released once it hasn't been refreshed for a moment
		over = env <= 0f && (s.heldUntil < 0f || now - s.heldUntil > 0.1f);
		if (env <= 0f)
		{
			return Vector2.zero;
		}
		var wave = -Mathf.Sin(2f * Mathf.PI * s.freq * age) * s.strength * env;
		Vector2 along;
		switch (s.dir)
		{
		case "horizontal":
			along = new Vector2(1f, 0f);
			break;
		case "vertical":
			along = new Vector2(0f, 1f);
			break;
		case "random":
		{
			// a new direction every half swing
			var n = Mathf.FloorToInt(2f * s.freq * age);
			var x = Mathf.Sin(s.seed * 127.1f + n * 311.7f) * 43758.5453f;
			var ang = (x - Mathf.Floor(x)) * 2f * Mathf.PI;
			along = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
			break;
		}
		default:
			// like the game's Camera_Shake clips: x and y swing opposite ways
			along = new Vector2(1f, -1f);
			break;
		}
		return along * wave;
	}

	private void LateUpdate()
	{
		if (m_Target == null)
		{
			return;
		}
		// what it would be without the shake: the clips' position when they set one this frame, else where it was before
		var cur = m_Target.localPosition;
		m_Base = m_Applied && cur == m_LastSet ? m_Base : cur;
		var now = Time.unscaledTime;
		var sum = Vector2.zero;
		for (var i = m_Shakes.Count - 1; i >= 0; i--)
		{
			bool over;
			sum += Offset(m_Shakes[i], now, out over);
			if (over)
			{
				m_Shakes.RemoveAt(i);
			}
		}
		if (m_Shakes.Count == 0)
		{
			if (m_Applied)
			{
				m_Target.localPosition = m_Base;
				m_Applied = false;
			}
			return;
		}
		m_LastSet = m_Base + new Vector3(sum.x, sum.y, 0f);
		m_Target.localPosition = m_LastSet;
		m_Applied = true;
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
		{
			s_Instance = null;
		}
	}
}
