using System.Collections.Generic;
using UnityEngine;

// Stinkeye's mark on a bird: a big crosshair around it (prefab SkillFX_Curse_StinkeyeMark, built by
// Assets/Editor/StinkeyeMarkBuilder.cs, shown/updated by Skills.Stinkeye.RefreshIndicators).
// - The same size on every bird: each LateUpdate the root undoes the bone's (and the rig's) scale and rotation, so it
//   is m_Size units of the bird rig's own (unscaled-bone) space whatever the bird, and follows only the bone's position.
// - Regular (#D1CC4B): Kick() spins it up hard, and it slows to one turn per 1.5 s over 1.5 s.
// - Empowered (#BB192E): the colour fades over, it speeds up to one turn per 0.7 s over 1.5 s, and a spike grows from
//   the outer end of each line, pointing outward: it peeks out, then stabs out past its length (flicking off short
//   streaks) and settles.
// The Start/End clips animate m_Fade and the "Pop" child's scale; the spin, colour and spikes are code.
public class StinkeyeMark : MonoBehaviour
{
	public const float RegularSecondsPerTurn = 3f;

	public const float EmpoweredSecondsPerTurn = 2.4f;

	public Color m_RegularColor = new Color(0xD1 / 255f, 0xCC / 255f, 0x4B / 255f, 1f);

	public Color m_EmpoweredColor = new Color(0xBB / 255f, 0x19 / 255f, 0x2E / 255f, 1f);

	// Spin right after a (re)application, in degrees per second
	public float m_KickDegreesPerSecond = 1800f;

	public float m_SpeedChangeTime = 1.5f;

	public float m_ColorFadeTime = 0.5f;

	// Uniform size in battle units (the bird rig's own units): 1 = the crosshair as built
	public float m_Size = 0.85f;

	// In front of the bird and of the tilted blue selection ring at its feet (CharacterControlHUD), below the health
	// bar (-1000); rig units
	public float m_DepthOffset = -300f;

	public Transform m_Spin;

	public Renderer[] m_Tinted = new Renderer[0];

	// Pivots at the base of each spike; their local +y points out along the line, length 1 = full spike
	public Transform[] m_Spikes = new Transform[0];

	// Spike length in local units at scale 1, for where the streaks leave the tip
	public float m_SpikeLength = 40f;

	// Streak quad: head (round) at the origin, tail towards +y at 1
	public Mesh m_StreakMesh;

	public Material m_StreakMaterial;

	// 0..1, animated by the Start / End clips
	public float m_Fade = 1f;

	// The mark (BattleEffectGameData) this shows, set by Skills.Stinkeye: a different one = re-applied
	[System.NonSerialized]
	public object m_MarkData;

	private const float SpikeDelay = 0.18f;

	private const float SpikeStagger = 0.05f;

	private const float PeekEnd = 0.12f;

	private const float HoldEnd = 0.34f;

	private const float StabEnd = 0.42f;

	private const float SettleEnd = 0.68f;

	private const float PeekLength = 0.3f;

	private const float Overshoot = 1.42f;

	private const float Gravity = 420f;

	private const float StreakDepth = -2f;

	private class Streak
	{
		public Transform Transform;

		public Renderer Renderer;

		public Vector3 Velocity;

		public float Age;

		public float Life;

		public float Length;
	}

	private readonly List<Streak> m_Streaks = new List<Streak>();

	private MaterialPropertyBlock m_Block;

	private CharacterAssetController m_Rig;

	private bool m_Empowered;

	private float m_Angle;

	private float m_Speed;

	private float m_SpeedFrom;

	private float m_SpeedTo;

	private float m_SpeedTime = float.MaxValue;

	private bool m_SpeedDecays;

	private Color m_Color;

	private Color m_ColorFrom;

	private float m_ColorTime = float.MaxValue;

	// Time since the spikes started growing (empowered) or retracting; < 0 = no spikes
	private float m_SpikeTime = -1f;

	private bool m_SpikesOut;

	private bool[] m_Stabbed = new bool[0];

	private float[] m_RetractFrom = new float[0];

	public bool IsEmpowered
	{
		get
		{
			return m_Empowered;
		}
	}

	public void Awake()
	{
		m_Block = new MaterialPropertyBlock();
		m_Color = m_RegularColor;
		m_Stabbed = new bool[m_Spikes.Length];
		m_RetractFrom = new float[m_Spikes.Length];
		SetSpikes(0f);
		m_Angle = Random.Range(0f, 90f);
		Kick();
	}

	// Spin up hard and settle to the current state's speed: a fresh (or re-applied) mark
	public void Kick()
	{
		m_Speed = Mathf.Max(m_Speed, m_KickDegreesPerSecond);
		StartSpeedChange(true);
	}

	public void SetEmpowered(bool empowered)
	{
		if (empowered == m_Empowered)
		{
			return;
		}
		m_Empowered = empowered;
		StartSpeedChange(false);
		m_ColorFrom = m_Color;
		m_ColorTime = 0f;
		m_SpikesOut = empowered;
		m_SpikeTime = 0f;
		for (var i = 0; i < m_Spikes.Length; i++)
		{
			m_Stabbed[i] = false;
			m_RetractFrom[i] = m_Spikes[i] ? m_Spikes[i].localScale.y : 0f;
		}
	}

	private void StartSpeedChange(bool decays)
	{
		m_SpeedFrom = m_Speed;
		m_SpeedTo = 360f / (m_Empowered ? EmpoweredSecondsPerTurn : RegularSecondsPerTurn);
		m_SpeedTime = 0f;
		m_SpeedDecays = decays;
	}

	private void Update()
	{
		Step(Time.deltaTime);
	}

	// One frame of spin, colour, spikes and streaks (public for the builder's edit-mode previews)
	public void Step(float dt)
	{
		UpdateSpeed(dt);
		m_Angle = Mathf.Repeat(m_Angle - m_Speed * dt, 360f);
		if (m_Spin)
		{
			m_Spin.localRotation = Quaternion.Euler(0f, 0f, m_Angle);
		}
		UpdateColor(dt);
		UpdateSpikes(dt);
		UpdateStreaks(dt);
	}

	private void UpdateSpeed(float dt)
	{
		if (m_SpeedTime >= m_SpeedChangeTime)
		{
			m_Speed = m_SpeedTo;
			return;
		}
		m_SpeedTime += dt;
		var u = Mathf.Clamp01(m_SpeedTime / m_SpeedChangeTime);
		// a kick bleeds off its momentum (fast at first, easing into the cruise speed); a state change eases both ends
		var k = m_SpeedDecays ? 1f - (1f - u) * (1f - u) * (1f - u) : u * u * (3f - 2f * u);
		m_Speed = Mathf.Lerp(m_SpeedFrom, m_SpeedTo, k);
	}

	private void UpdateColor(float dt)
	{
		var target = m_Empowered ? m_EmpoweredColor : m_RegularColor;
		if (m_ColorTime < m_ColorFadeTime)
		{
			m_ColorTime += dt;
			var u = Mathf.Clamp01(m_ColorTime / m_ColorFadeTime);
			m_Color = Color.Lerp(m_ColorFrom, target, u * u * (3f - 2f * u));
		}
		else
		{
			m_Color = target;
		}
		var color = m_Color;
		color.a = Mathf.Clamp01(m_Fade);
		m_Block.SetColor("_Color", color);
		foreach (var tinted in m_Tinted)
		{
			if (tinted)
			{
				tinted.SetPropertyBlock(m_Block);
			}
		}
	}

	private void UpdateSpikes(float dt)
	{
		if (m_SpikeTime < 0f)
		{
			return;
		}
		m_SpikeTime += dt;
		var done = true;
		for (var i = 0; i < m_Spikes.Length; i++)
		{
			var spike = m_Spikes[i];
			if (!spike)
			{
				continue;
			}
			float length;
			float width;
			if (m_SpikesOut)
			{
				var t = m_SpikeTime - SpikeDelay - i * SpikeStagger;
				SpikeOut(t, out length, out width);
				if (!m_Stabbed[i] && t >= (HoldEnd + StabEnd) * 0.5f)
				{
					m_Stabbed[i] = true;
					SpawnStreaks(spike);
				}
				done &= t >= SettleEnd;
			}
			else
			{
				var u = Mathf.Clamp01(m_SpikeTime / 0.2f);
				length = m_RetractFrom[i] * (1f - u * u);
				width = 1f;
				done &= u >= 1f;
			}
			spike.localScale = new Vector3(width, length, 1f);
			spike.gameObject.SetActive(length > 0.001f);
		}
		if (done)
		{
			m_SpikeTime = -1f;
		}
	}

	// Spike length / width at t seconds into its growth: peek, a nervous hold, a stab past full length, settle.
	private static void SpikeOut(float t, out float length, out float width)
	{
		if (t <= 0f)
		{
			length = 0f;
			width = 0.7f;
		}
		else if (t < PeekEnd)
		{
			var u = t / PeekEnd;
			length = PeekLength * (1f - (1f - u) * (1f - u));
			width = 0.7f;
		}
		else if (t < HoldEnd)
		{
			length = PeekLength + 0.035f * Mathf.Sin((t - PeekEnd) * 70f);
			width = 0.7f;
		}
		else if (t < StabEnd)
		{
			var u = (t - HoldEnd) / (StabEnd - HoldEnd);
			length = Mathf.Lerp(PeekLength, Overshoot, u * u);
			width = Mathf.Lerp(0.7f, 1.12f, u);
		}
		else if (t < SettleEnd)
		{
			// damped spring from the overshoot down to 1
			var u = (t - StabEnd) / (SettleEnd - StabEnd);
			var spring = Mathf.Cos(u * Mathf.PI * 1.5f) * Mathf.Exp(-u * 3.2f);
			length = 1f + (Overshoot - 1f) * spring;
			width = 1f + 0.12f * spring;
		}
		else
		{
			length = 1f;
			width = 1f;
		}
	}

	private void SetSpikes(float length)
	{
		foreach (var spike in m_Spikes)
		{
			if (spike)
			{
				spike.localScale = new Vector3(1f, length, 1f);
				spike.gameObject.SetActive(length > 0.001f);
			}
		}
	}

	// A few short streaks flicked off a blade's tip as it stabs out: thrown outwards (and along the spin), slowing down
	private void SpawnStreaks(Transform spike)
	{
		if (!m_StreakMesh || !m_StreakMaterial)
		{
			return;
		}
		var tip = transform.InverseTransformPoint(spike.TransformPoint(new Vector3(0f, m_SpikeLength, 0f)));
		var outward = transform.InverseTransformDirection(spike.up);
		outward.z = 0f;
		outward.Normalize();
		// clockwise spin: the tip moves along (outward.y, -outward.x)
		var along = new Vector3(outward.y, -outward.x, 0f);
		var tipSpeed = m_Speed * Mathf.Deg2Rad * new Vector2(tip.x, tip.y).magnitude;
		var count = Random.Range(2, 4);
		for (var i = 0; i < count; i++)
		{
			var go = new GameObject("Streak");
			go.layer = gameObject.layer;
			go.transform.SetParent(transform, false);
			var side = (i - (count - 1) * 0.5f) * 14f + Random.Range(-4f, 4f);
			go.transform.localPosition = new Vector3(tip.x, tip.y, StreakDepth) + along * side;
			go.AddComponent<MeshFilter>().sharedMesh = m_StreakMesh;
			var renderer = go.AddComponent<MeshRenderer>();
			renderer.sharedMaterial = m_StreakMaterial;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			renderer.receiveShadows = false;
			var spread = Quaternion.Euler(0f, 0f, side * 1.6f + Random.Range(-10f, 10f));
			var streak = new Streak
			{
				Transform = go.transform,
				Renderer = renderer,
				Velocity = spread * outward * Random.Range(320f, 520f) + along * tipSpeed * Random.Range(0.1f, 0.25f),
				Life = Random.Range(0.32f, 0.5f),
				Length = Random.Range(30f, 48f)
			};
			m_Streaks.Add(streak);
			PlaceStreak(streak);
		}
	}

	private void UpdateStreaks(float dt)
	{
		for (var i = m_Streaks.Count - 1; i >= 0; i--)
		{
			var streak = m_Streaks[i];
			streak.Age += dt;
			if (streak.Age >= streak.Life || !streak.Transform)
			{
				if (streak.Transform)
				{
					Destroy(streak.Transform.gameObject);
				}
				m_Streaks.RemoveAt(i);
				continue;
			}
			streak.Velocity += Vector3.down * Gravity * dt;
			streak.Velocity *= 1f - 3f * dt;
			streak.Transform.localPosition += streak.Velocity * dt;
			PlaceStreak(streak);
		}
	}

	private void PlaceStreak(Streak streak)
	{
		var u = streak.Age / streak.Life;
		// stretches out as it leaves, then shrinks away
		var length = streak.Length * (u < 0.25f ? 0.4f + 0.6f * u / 0.25f : 1f - 0.7f * (u - 0.25f) / 0.75f);
		// the texture's tail points +y: trail it behind the motion
		var v = new Vector2(streak.Velocity.x, streak.Velocity.y);
		var angle = Mathf.Atan2(-v.x, v.y) * Mathf.Rad2Deg + 180f;
		streak.Transform.localRotation = Quaternion.Euler(0f, 0f, angle);
		streak.Transform.localScale = new Vector3(streak.Length, length, 1f);
		var color = m_Color;
		color.a = Mathf.Clamp01(m_Fade) * Mathf.Clamp01((1f - u) * 2.5f);
		m_Block.SetColor("_Color", color);
		streak.Renderer.SetPropertyBlock(m_Block);
	}

	// Same size and upright whatever the bone and rig do: undo the parents' scale and rotation
	public void LateUpdate()
	{
		var parent = transform.parent;
		if (!parent)
		{
			return;
		}
		if (!m_Rig)
		{
			m_Rig = GetComponentInParent<CharacterAssetController>();
		}
		// the rig root's scale: the units the bird art is drawn in (the battle area alone is about twice that)
		var reference = m_Rig ? m_Rig.transform : null;
		var world = (reference ? Mathf.Abs(reference.lossyScale.y) : 1f) * m_Size;
		var parentScale = parent.lossyScale;
		transform.localScale = new Vector3(world / NonZero(parentScale.x), world / NonZero(parentScale.y), 1f);
		transform.rotation = reference ? reference.rotation : Quaternion.identity;
		transform.position = parent.position + new Vector3(0f, 0f, m_DepthOffset * world);
	}

	private static float NonZero(float v)
	{
		return Mathf.Abs(v) < 0.0001f ? 0.0001f : v;
	}

	private void OnDestroy()
	{
		foreach (var streak in m_Streaks)
		{
			if (streak.Transform)
			{
				Destroy(streak.Transform.gameObject);
			}
		}
		m_Streaks.Clear();
	}
}
