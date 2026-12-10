using System.Collections.Generic;
using UnityEngine;

// Plays on a thorn ring (SkillFX_Blessing_ThornShield / _RoseShield) when its thorns retaliate: the spinning vines
// expand a little, the spikes grow longer and flash white at the climax, then everything settles back.
//
// The spikes are baked into the ring's texture, so the growth is a flipbook: Resources/ThornShieldBurst/<texture>.png
// holds FRAMES frames of it stacked vertically (ArtSource/ThornShieldBurst/burst.py; the last one is the untouched
// texture). The longer spikes reach past the ring's band, so while it plays each Part_NN is swapped for a taller copy
// of its segment (same angles, radius and UVs, so the rest frame looks the same) that shows the frames.
//
// BattleEffectGameData.EvaluateEffect plays it instead of the ring's "Trigger" clip.
public class ThornShieldBurst : MonoBehaviour
{
	public const float Duration = 0.5f;

	private const int Frames = 16;

	// Mirrors burst.py: the climax (spikes longest, flash) at GrowEnd of the burst, back to rest at ReturnEnd
	private const float GrowEnd = 0.30f;

	private const float ReturnEnd = 0.90f;

	// How much wider the ring gets at the climax
	private const float MaxExpand = 0.12f;

	// The ring's parts: 12 segments of 30 degrees at radius 120; part n spans the angles 15 - 30 (n - 1) down to
	// -15 - 30 (n - 1) (measured atan2(x, -z)), u = 0.6 - angle / 60, v = 0.52 - y * 0.46 / 64 for y in -32..32
	private const float Radius = 120f;

	private const float HalfHeight = 64f;

	private static readonly Dictionary<string, Texture2D> s_Atlases = new Dictionary<string, Texture2D>();

	private static readonly Mesh[] s_TallMeshes = new Mesh[12];

	private class Part
	{
		public MeshRenderer Original;

		public MeshRenderer Tall;
	}

	private readonly List<Part> m_Parts = new List<Part>();

	private Transform m_Ring;

	private Vector3 m_RingScale;

	private MaterialPropertyBlock m_Block;

	private float m_Start = -1f;

	private bool m_Built;

	// Starts (or restarts) the burst on a thorn ring effect; false when the object isn't one this can play on
	public static bool Play(GameObject ring)
	{
		if (ring == null)
		{
			return false;
		}
		var burst = ring.GetComponent<ThornShieldBurst>();
		if (burst == null)
		{
			burst = ring.AddComponent<ThornShieldBurst>();
		}
		if (!burst.Build())
		{
			Destroy(burst);
			return false;
		}
		burst.Restart();
		return true;
	}

	private bool Build()
	{
		if (m_Built)
		{
			return m_Parts.Count > 0;
		}
		m_Built = true;
		m_Ring = FindChild(transform, "RotationRoot");
		if (m_Ring == null)
		{
			return false;
		}
		m_Block = new MaterialPropertyBlock();
		for (var i = 0; i < m_Ring.childCount; i++)
		{
			var child = m_Ring.GetChild(i);
			int index;
			if (!child.name.StartsWith("Part_") || !int.TryParse(child.name.Substring(5), out index) || index < 1 || index > 12)
			{
				continue;
			}
			var renderer = child.GetComponent<MeshRenderer>();
			if (renderer == null || renderer.sharedMaterial == null || renderer.sharedMaterial.mainTexture == null)
			{
				continue;
			}
			var atlas = AtlasFor(renderer.sharedMaterial.mainTexture.name);
			if (atlas == null)
			{
				continue;
			}
			var tall = new GameObject("BurstPart");
			tall.layer = child.gameObject.layer;
			tall.transform.SetParent(child, false);
			tall.AddComponent<MeshFilter>().sharedMesh = TallMesh(index);
			var tallRenderer = tall.AddComponent<MeshRenderer>();
			tallRenderer.sharedMaterial = renderer.sharedMaterial;
			tallRenderer.sortingLayerID = renderer.sortingLayerID;
			tallRenderer.sortingOrder = renderer.sortingOrder;
			tallRenderer.enabled = false;
			m_Block.Clear();
			m_Block.SetTexture("_MainTex", atlas);
			tallRenderer.SetPropertyBlock(m_Block);
			m_Parts.Add(new Part { Original = renderer, Tall = tallRenderer });
		}
		return m_Parts.Count > 0;
	}

	private static Transform FindChild(Transform root, string name)
	{
		if (root.name == name)
		{
			return root;
		}
		for (var i = 0; i < root.childCount; i++)
		{
			var found = FindChild(root.GetChild(i), name);
			if (found != null)
			{
				return found;
			}
		}
		return null;
	}

	private static Texture2D AtlasFor(string textureName)
	{
		Texture2D atlas;
		if (!s_Atlases.TryGetValue(textureName, out atlas))
		{
			atlas = Resources.Load<Texture2D>("ThornShieldBurst/" + textureName);
			s_Atlases[textureName] = atlas;
		}
		return atlas;
	}

	private static Mesh TallMesh(int index)
	{
		var mesh = s_TallMeshes[index - 1];
		if (mesh != null)
		{
			return mesh;
		}
		var vertices = new List<Vector3>();
		var uvs = new List<Vector2>();
		var colors = new List<Color>();
		var top = 15f - 30f * (index - 1);
		for (var c = 0; c < 3; c++)
		{
			var angle = top - 15f * c;
			var rad = angle * Mathf.Deg2Rad;
			var x = Radius * Mathf.Sin(rad);
			var z = -Radius * Mathf.Cos(rad);
			var u = 0.6f - angle / 60f;
			foreach (var y in new[] { -HalfHeight, HalfHeight })
			{
				vertices.Add(new Vector3(x, y, z));
				uvs.Add(new Vector2(u, 0.52f - y * 0.46f / 64f));
				colors.Add(Color.white);
			}
		}
		mesh = new Mesh();
		mesh.name = "ThornShieldBurst_Part_" + index.ToString("00");
		mesh.SetVertices(vertices);
		mesh.SetUVs(0, uvs);
		mesh.SetColors(colors);
		mesh.SetTriangles(new[] { 0, 1, 3, 0, 3, 2, 2, 3, 5, 2, 5, 4 }, 0);
		mesh.RecalculateBounds();
		s_TallMeshes[index - 1] = mesh;
		return mesh;
	}

	private void Restart()
	{
		if (m_Start < 0f)
		{
			m_RingScale = m_Ring.localScale;
		}
		m_Start = Time.time;
		foreach (var part in m_Parts)
		{
			part.Original.enabled = false;
			part.Tall.enabled = true;
		}
		Apply(0f);
	}

	private void Update()
	{
		if (m_Start < 0f)
		{
			return;
		}
		var t = (Time.time - m_Start) / Duration;
		if (t >= 1f)
		{
			Stop();
			return;
		}
		Apply(t);
	}

	private void Apply(float t)
	{
		var frame = Mathf.Clamp(Mathf.FloorToInt(t * Frames), 0, Frames - 1);
		// frame 0 is the top of the atlas
		var st = new Vector4(1f, 1f / Frames, 0f, (Frames - 1 - frame) / (float)Frames);
		foreach (var part in m_Parts)
		{
			part.Tall.GetPropertyBlock(m_Block);
			m_Block.SetVector("_MainTex_ST", st);
			part.Tall.SetPropertyBlock(m_Block);
		}
		// the ring spins about y: widen it in x and z only
		var expand = 1f + MaxExpand * Envelope(t);
		m_Ring.localScale = new Vector3(m_RingScale.x * expand, m_RingScale.y, m_RingScale.z * expand);
	}

	private static float Envelope(float t)
	{
		if (t <= GrowEnd)
		{
			var u = t / GrowEnd;
			return 1f - (1f - u) * (1f - u) * (1f - u);
		}
		var s = Mathf.Clamp01((t - GrowEnd) / (ReturnEnd - GrowEnd));
		return 1f - s * s * (3f - 2f * s);
	}

	private void Stop()
	{
		if (m_Start < 0f)
		{
			return;
		}
		m_Start = -1f;
		if (m_Ring != null)
		{
			m_Ring.localScale = m_RingScale;
		}
		foreach (var part in m_Parts)
		{
			if (part.Original != null)
			{
				part.Original.enabled = true;
			}
			if (part.Tall != null)
			{
				part.Tall.enabled = false;
			}
		}
	}

	private void OnDisable()
	{
		Stop();
	}
}
