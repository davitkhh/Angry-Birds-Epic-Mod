using System.Collections.Generic;
using UnityEngine;

// Add-ons on a Combatant Forge projectile's pieces (Tools/CombatantForge projectiles.py: a component's "sparks" and
// "beams"): the PigBomb's lit-fuse spark (FuseSpark's art, clip and stencil) and eye beams (HelmetBeams' cones and
// flares). ForgeProjectileRunner keeps one of these on each pooled piece sprite of a component that has add-ons and
// places it every frame after the piece.
//
// Points are in the component's space: pixels from its origin, y up, which is the piece sprite's local space (its
// sprite is 1 pixel per unit with the pivot at the origin). The spark rocks upright (not turned with the piece), scaled
// with it; beams turn and flip with it. Both fade with the piece. The component's layers above an add-on are baked into
// its cover: over the spark only where the stars are (stencil), over the beams while they shine (as HelmetBeams).
// Beams shine "always", or flash when the piece appears ("spawn"), or when its shot hits / bounces ("hit", "bounce").
// Bells hang off the piece (ScytheBells in free mode: the same swing, knocks and sound) and get jolted on their "shake"
// moments (spawn / hit / bounce).
public class ForgeProjectileAddons : MonoBehaviour
{
	// Something that happened to the piece's shot, `ago` seconds before now.
	public struct Moment
	{
		public string kind;

		public float ago;
	}

	private class SparkPart
	{
		public ForgeProjectiles.SparkAddon Def;

		public SpriteRenderer Outer;

		public SpriteRenderer Inner;

		public SpriteRenderer Cover;
	}

	private class BeamsPart
	{
		public ForgeProjectiles.BeamsAddon Def;

		public GameObject Root;

		public Mesh Mesh;

		public SpriteRenderer Cover;

		public float Seed;
	}

	private static Shader s_BeamShader;

	private static Material s_SparkCoverMaterial;

	private static Material s_BeamsCoverMaterial;

	private readonly List<SparkPart> m_Sparks = new List<SparkPart>();

	private readonly List<BeamsPart> m_Beams = new List<BeamsPart>();

	private float m_Seed;

	private readonly List<ScytheBells> m_Bells = new List<ScytheBells>();

	// the projectile clock at the last Place (moments after it are new: they jolt the bells); below 0 = just shown
	private float m_LastClock = -1f;

	public static ForgeProjectileAddons For(SpriteRenderer piece, ForgeProjectiles.Comp c, int layer)
	{
		var addons = piece.GetComponent<ForgeProjectileAddons>();
		if (addons == null)
		{
			addons = piece.gameObject.AddComponent<ForgeProjectileAddons>();
			addons.Build(piece, c, layer);
		}
		return addons;
	}

	private ForgeProjectiles.Comp m_Comp;

	private void Build(SpriteRenderer piece, ForgeProjectiles.Comp c, int layer)
	{
		m_Comp = c;
		m_Seed = Random.value * FuseSpark.LoopSeconds;
		if (c.sparks != null)
		{
			foreach (var def in c.sparks)
			{
				var part = new SparkPart { Def = def };
				part.Outer = Renderer("ForgeSpark_Outer", FuseSpark.OuterSprite(), FuseSpark.SparkMaterial(), layer);
				part.Inner = Renderer("ForgeSpark_Inner", FuseSpark.InnerSprite(), FuseSpark.SparkMaterial(), layer);
				if (def.m_Cover != null)
				{
					if (s_SparkCoverMaterial == null)
					{
						var shader = Shader.Find("Hidden/FuseSpark/Cover");
						s_SparkCoverMaterial = shader != null ? new Material(shader) : null;
					}
					if (s_SparkCoverMaterial != null)
					{
						part.Cover = CoverRenderer("ForgeSpark_Cover", def.m_Cover, s_SparkCoverMaterial, layer);
					}
				}
				m_Sparks.Add(part);
			}
		}
		if (c.beams != null)
		{
			if (s_BeamShader == null)
			{
				s_BeamShader = HelmetBeams.FirstShader("Legacy Shaders/Particles/Additive", "Particles/Additive", "Sprites/Default");
			}
			foreach (var def in c.beams)
			{
				if (def.eyes == null || def.eyes.Length < 2)
				{
					continue;
				}
				var part = new BeamsPart { Def = def, Seed = Random.value * 100f };
				part.Root = new GameObject("ForgeBeams");
				part.Root.hideFlags = HideFlags.DontSave;
				part.Root.layer = layer;
				part.Mesh = new Mesh { name = "ForgeBeams" };
				part.Mesh.MarkDynamic();
				part.Root.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
				var material = new Material(s_BeamShader) { mainTexture = Texture2D.whiteTexture };
				if (material.HasProperty("_TintColor"))
				{
					material.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
				}
				var renderer = part.Root.AddComponent<MeshRenderer>();
				renderer.sharedMaterial = material;
				renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				renderer.receiveShadows = false;
				if (def.m_Cover != null)
				{
					if (s_BeamsCoverMaterial == null)
					{
						var shader = Shader.Find("Sprites/Default");
						s_BeamsCoverMaterial = shader != null ? new Material(shader) : null;
					}
					if (s_BeamsCoverMaterial != null)
					{
						part.Cover = CoverRenderer("ForgeBeams_Cover", def.m_Cover, s_BeamsCoverMaterial, layer);
					}
				}
				m_Beams.Add(part);
			}
		}
		if (c.bells != null)
		{
			for (var i = 0; i < c.bells.Length; i++)
			{
				if (c.bells[i] != null)
				{
					var bells = ScytheBells.AttachFree(gameObject, transform, c.bells[i], i);
					bells.Hidden = true;
					m_Bells.Add(bells);
				}
			}
		}
	}

	private static SpriteRenderer Renderer(string name, Sprite sprite, Material material, int layer)
	{
		// not parented to the piece: the spark keeps its own upright rocking
		var go = new GameObject(name);
		go.hideFlags = HideFlags.DontSave;
		go.layer = layer;
		var renderer = go.AddComponent<SpriteRenderer>();
		if (material != null)
		{
			renderer.sharedMaterial = material;
		}
		renderer.sprite = sprite;
		renderer.enabled = false;
		return renderer;
	}

	private SpriteRenderer CoverRenderer(string name, Sprite sprite, Material material, int layer)
	{
		// under the piece sprite: the cover is the component's own art, placed as the piece is
		var go = new GameObject(name);
		go.layer = layer;
		go.transform.SetParent(transform, false);
		var renderer = go.AddComponent<SpriteRenderer>();
		renderer.sharedMaterial = material;
		renderer.sprite = sprite;
		renderer.enabled = false;
		return renderer;
	}

	// time: the projectile's clock; age: seconds since the piece appeared; moments: its shot's hits and bounces so far.
	// picture: which of the component's pictures the piece shows (0 = its usual one, n = a sprite change's,
	// Comp.changes); add-ons of the other pictures are hidden.
	public void Place(float time, float age, List<Moment> moments, float alpha, int picture = 0)
	{
		var sprite = transform;
		var ex = (Vector2)sprite.TransformVector(Vector3.right);
		var ey = (Vector2)sprite.TransformVector(Vector3.up);
		var unit = 0.5f * (ex.magnitude + ey.magnitude);
		var mirrored = ex.x * ey.y - ex.y * ey.x < 0f;
		var z = sprite.position.z;
		alpha = Mathf.Clamp01(alpha);
		for (var k = 0; k < m_Sparks.Count; k++)
		{
			var part = m_Sparks[k];
			if (OtherPhase(part.Def.phase, picture))
			{
				HideSpark(part);
				continue;
			}
			// several sparks: each one (and its cover) a little in front of the one below it in the component's stack
			var dz = 0.0012f * k;
			Vector2 outerScale;
			float angle, innerScale;
			FuseSpark.Pose(time + m_Seed, out outerScale, out angle, out innerScale);
			if (mirrored)
			{
				angle = -angle;
			}
			var at = sprite.TransformPoint(new Vector3(part.Def.x, part.Def.y, 0f));
			var size = unit * Mathf.Max(0.001f, part.Def.scale);
			var colour = new Color(1f, 1f, 1f, alpha);
			Star(part.Outer, new Vector3(at.x, at.y, z - 0.003f - dz), size * outerScale, angle, colour);
			Star(part.Inner, new Vector3(at.x, at.y, z - 0.0035f - dz), size * outerScale * innerScale, angle, colour);
			if (part.Cover != null)
			{
				part.Cover.transform.localPosition = new Vector3(0f, 0f, -(0.004f + dz) / Mathf.Max(1e-4f, Mathf.Abs(sprite.lossyScale.z)));
				part.Cover.color = colour;
				part.Cover.enabled = true;
			}
		}
		for (var i = 0; i < m_Bells.Count; i++)
		{
			var bells = m_Bells[i];
			if (bells == null)
			{
				continue;
			}
			bells.Hidden = false;
			bells.Alpha = alpha;
			var shake = m_Comp.bells[i].shake;
			var jolt = Has(shake, "spawn") && time - age > m_LastClock;
			if (moments != null)
			{
				foreach (var m in moments)
				{
					jolt |= (m.kind == "hit" || m.kind == "bounce") && Has(shake, m.kind) && time - m.ago > m_LastClock;
				}
			}
			if (jolt)
			{
				bells.Shake();
			}
		}
		m_LastClock = time;
		foreach (var part in m_Beams)
		{
			var level = OtherPhase(part.Def.phase, picture) ? 0f : BeamLevel(part, age, moments) * alpha;
			if (level <= 0.003f)
			{
				ShowBeams(part, false);
				continue;
			}
			ShowBeams(part, true);
			DrawBeams(part, sprite, z - 0.005f, level);
			if (part.Cover != null)
			{
				part.Cover.transform.localPosition = new Vector3(0f, 0f, -0.006f / Mathf.Max(1e-4f, Mathf.Abs(sprite.lossyScale.z)));
				part.Cover.color = new Color(1f, 1f, 1f, alpha);
			}
		}
	}

	private static void Star(SpriteRenderer renderer, Vector3 position, Vector2 scale, float angle, Color colour)
	{
		if (renderer == null)
		{
			return;
		}
		var t = renderer.transform;
		t.position = position;
		t.rotation = Quaternion.Euler(0f, 0f, angle);
		t.localScale = new Vector3(scale.x, scale.y, 1f);
		renderer.color = colour;
		renderer.enabled = true;
	}

	private static bool Has(string[] on, string token)
	{
		return on != null && System.Array.IndexOf(on, token) >= 0;
	}

	private static float BeamLevel(BeamsPart part, float age, List<Moment> moments)
	{
		var def = part.Def;
		var duration = Mathf.Max(0.05f, def.duration);
		var level = 0f;
		if (Has(def.on, "always"))
		{
			level = 0.88f + 0.12f * Mathf.PerlinNoise(part.Seed, age * 18f);
		}
		if (Has(def.on, "spawn"))
		{
			level = Mathf.Max(level, Flash(age - def.delay, duration, part.Seed));
		}
		if (moments != null)
		{
			foreach (var m in moments)
			{
				if ((m.kind == "hit" || m.kind == "bounce") && Has(def.on, m.kind))
				{
					level = Mathf.Max(level, Flash(m.ago - def.delay, duration, part.Seed + m.ago));
				}
			}
		}
		return level * Mathf.Max(0f, def.intensity);
	}

	private static float Flash(float t, float duration, float seed)
	{
		return t < 0f || t > duration ? 0f : HelmetBeams.Brightness(t, duration, seed);
	}

	private static void DrawBeams(BeamsPart part, Transform sprite, float depth, float brightness)
	{
		var def = part.Def;
		var color = HelmetBeams.Hex(def.color, new Color(1f, 0.85f, 0.25f));
		var core = Color.Lerp(color, Color.white, 0.65f);
		var vertices = new List<Vector3>();
		var colors = new List<Color>();
		var triangles = new List<int>();
		System.Func<Vector2, Vector3> world = p =>
		{
			var w = sprite.TransformPoint(new Vector3(p.x, p.y, 0f));
			return new Vector3(w.x, w.y, depth);
		};
		var direction = new Vector2(def.dirX, def.dirY);
		direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector2.right;
		var across = new Vector2(-direction.y, direction.x);
		var length = Mathf.Max(10f, def.length);
		var spread = Mathf.Clamp(def.spread, 1f, 170f);
		for (var i = 0; i + 1 < def.eyes.Length; i += 2)
		{
			var eye = new Vector2(def.eyes[i], def.eyes[i + 1]);
			HelmetBeams.Cone(vertices, colors, triangles, world, eye, direction, across, length, spread * 0.5f, 6f, color, 0.6f * brightness);
			HelmetBeams.Cone(vertices, colors, triangles, world, eye, direction, across, length * 0.75f, spread * 0.17f, 3.5f, core, 0.85f * brightness);
			HelmetBeams.Disc(vertices, colors, triangles, world, eye, 30f, color, 0.45f * brightness);
			HelmetBeams.Disc(vertices, colors, triangles, world, eye, 11f, Color.Lerp(core, Color.white, 0.5f), brightness);
		}
		var mesh = part.Mesh;
		mesh.Clear();
		mesh.SetVertices(vertices);
		mesh.SetColors(colors);
		mesh.SetTriangles(triangles, 0);
		mesh.RecalculateBounds();
	}

	private static void ShowBeams(BeamsPart part, bool shown)
	{
		if (part.Root != null && part.Root.activeSelf != shown)
		{
			part.Root.SetActive(shown);
		}
		if (part.Cover != null)
		{
			part.Cover.enabled = shown;
		}
	}

	// The piece isn't drawn this frame (its pool slot is free).
	public void Hide()
	{
		m_LastClock = -1f;
		foreach (var bells in m_Bells)
		{
			if (bells != null)
			{
				bells.Hidden = true;
			}
		}
		foreach (var part in m_Sparks)
		{
			HideSpark(part);
		}
		foreach (var part in m_Beams)
		{
			ShowBeams(part, false);
		}
	}

	// an add-on of a picture the piece isn't showing (phase n: shown with picture n - 1; 0: always)
	private static bool OtherPhase(int phase, int picture)
	{
		return phase > 0 && phase - 1 != picture;
	}

	private static void HideSpark(SparkPart part)
	{
		if (part.Outer != null)
		{
			part.Outer.enabled = false;
		}
		if (part.Inner != null)
		{
			part.Inner.enabled = false;
		}
		if (part.Cover != null)
		{
			part.Cover.enabled = false;
		}
	}

	private void OnDestroy()
	{
		foreach (var part in m_Sparks)
		{
			if (part.Outer != null)
			{
				Destroy(part.Outer.gameObject);
			}
			if (part.Inner != null)
			{
				Destroy(part.Inner.gameObject);
			}
		}
		foreach (var part in m_Beams)
		{
			if (part.Root != null)
			{
				Destroy(part.Root.GetComponent<MeshRenderer>().sharedMaterial);
				Destroy(part.Mesh);
				Destroy(part.Root);
			}
		}
	}
}
