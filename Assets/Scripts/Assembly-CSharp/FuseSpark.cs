using System;
using System.Collections.Generic;
using UnityEngine;

// A lit fuse's spark on hand gear, animated at runtime (the gear's texture has no spark baked in).
// It reuses the PigBomb spark art (FX_Outer red star + FX_Inner yellow star, copied to Resources/FuseSpark/) and
// keeps it on the fuse tip of the gear's texture, animated exactly like the PigBomb's own fuse spark: its Idle clip's
// FX_Outer / FX_Inner keys (the outer star squashes/stretches and rocks +-28 degrees, the inner star rides on it and
// pulses 0.7-1.35), looped at 24 fps with SmoothMoves' flat-tangent easing. Each spark starts at a random point
// of the loop so several sparks don't flicker in step.
//
// Placement comes from Assets/Resources/FuseSparkConfig.json, written by ArtSource/GrilledCorn/grilled_corn.py:
// per entry the gear texture (or item NameIds), its slot, the fuse tip in texture pixels (x right, y down), the
// texture size and the spark's scale relative to the texture. The texture's pivot is read from the rig's atlas.
// Entries the Combatant Forge writes (Tools/CombatantForge/sparks.py, "forge": true) give the tip as "local" instead:
// sprite-local pixels, like ScytheBells' ringCentre.
//
// The spark draws in front of the whole character, so its own gear never hides it. Its stars mark the stencil
// (Resources/FuseSparkShaders); a Forge entry's "cover" (the slot's layers above the spark, baked) is drawn only there,
// then the bones in front of the gear's bone (BoneFrontCover). A slot can have several sparks (Forge entries with
// "order" 0, 1...): each one and its cover sit in front of the ones below it.
//
// Hooked next to ScytheBells.Refresh in CharacterAssetController (SetEquipmentItem, SetForgeFeatures).
// Hidden while the gear bone is hidden (e.g. thrown by ThrowMainHandAttack).
[DefaultExecutionOrder(10000)]
public class FuseSpark : MonoBehaviour
{
	[Serializable]
	public class Entry
	{
		public string texture;

		public string[] items;

		public string slot = "MainHand";

		public float[] tip;

		public float[] size;

		// The tip in the gear sprite's local space (pixels from the sprite's centre, y up), when set: the Combatant
		// Forge writes this (sparks.py), as its baked texture's size and pivot aren't known up front. tip/size unused then.
		public float[] local;

		public float scale = 0.42f;

		// Resources path of the slot's art above the spark (Forge), drawn over the spark's pixels only; its centre sits
		// at -coverPivot * size in the sprite's local space, like ScytheBells' cover.
		public string cover;

		public float[] coverPivot;

		// several sparks on one slot: its place among them, bottom first (Forge)
		public int order;
	}

	[Serializable]
	private class Table
	{
		public string outer = "FuseSpark/FX_Outer";

		public string inner = "FuseSpark/FX_Inner";

		public Entry[] entries;
	}

	private const float ClipFps = 24f;

	private const float ClipFrames = 59f;

	// PigBomb's Idle clip (24 fps, 60 frames, looping), FX_Outer / FX_Inner bones, flat-tangent keys:
	// { frame, value(s) }. FX_Inner is FX_Outer's child: it inherits the outer star's rotation and squash.
	private static readonly float[] OuterScaleKeys = { 0f, 1f, 0.7f, 2f, 0.6f, 1.1108f, 6f, 1f, 0.7f, 10f, 0.5991f, 1.1083f, 13f, 1f, 0.7f, 17f, 0.6018f, 1.1066f, 21f, 1f, 0.7f, 25f, 0.6009f, 1.1149f, 28f, 1f, 0.7f, 31f, 0.5938f, 1.1099f, 35f, 1f, 0.7f, 39f, 0.5982f, 1.1083f, 42f, 1f, 0.7f, 45f, 0.596f, 1.1058f, 49f, 1f, 0.7f, 53f, 0.5916f, 1.1066f, 56f, 1f, 0.7f, 59f, 1f, 0.7f };
	private static readonly float[] OuterRotationKeys = { 0f, 0f, 7f, 29.3925f, 19f, -26.7306f, 27f, 29.7347f, 37f, -27.5023f, 46f, 29.606f, 52f, -27.3737f, 59f, 0f };
	private static readonly float[] InnerImageScaleKeys = { 0f, 1f, 2f, 1.35f, 5f, 0.7f, 8f, 1.35f, 11f, 0.7f, 14f, 1.35f, 17f, 0.7f, 20f, 1.35f, 23f, 0.7f, 26f, 1.35f, 29f, 0.7f, 32f, 1.35f, 35f, 0.7f, 38f, 1.35f, 41f, 0.7f, 44f, 1.35f, 47f, 0.7f, 50f, 1.35f, 53f, 0.7f, 56f, 1.35f, 58f, 0.7f, 59f, 1f };

	private static Table s_Table;
	private static Sprite s_Outer;
	private static Sprite s_Inner;
	private static Material s_SparkMaterial;

	private SmoothMoves.BoneAnimation m_Animation;
	private Transform m_DepthAnchor;
	private Entry m_Entry;
	private string m_TextureName;
	private SpriteRenderer m_OuterRenderer;
	private SpriteRenderer m_InnerRenderer;
	private float m_Seed;
	private GameObject m_Cover;
	private Mesh m_CoverMesh;
	private Texture2D m_CoverTexture;
	private readonly BoneFrontCover m_Front = new BoneFrontCover("Hidden/FuseSpark/Cover");
	// the top spark of its slot: it alone redraws the bones in front (they'd be drawn twice over the others)
	private bool m_DrawsFront = true;

	private static Table Config()
	{
		if (s_Table != null)
		{
			return s_Table;
		}
		var asset = Resources.Load<TextAsset>("FuseSparkConfig");
		s_Table = asset != null ? JsonUtility.FromJson<Table>(asset.text) : null;
		return s_Table ?? (s_Table = new Table { entries = new Entry[0] });
	}

	private static Sprite LoadSprite(string path)
	{
		var texture = Resources.Load<Texture2D>(path);
		return texture != null ? Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 1f) : null;
	}

	private static bool Matches(Entry entry, CharacterAssetController asset)
	{
		if (entry == null || string.IsNullOrEmpty(entry.slot))
		{
			return false;
		}
		var item = asset.ShownItem(entry.slot);
		if (!string.IsNullOrEmpty(item) && entry.items != null && Array.IndexOf(entry.items, item) >= 0)
		{
			return true;
		}
		return !string.IsNullOrEmpty(entry.texture) && asset.ShownTexture(entry.slot) == entry.texture;
	}

	// Gives the character a FuseSpark for each matching entry (the game's own: one per slot; the Forge's: one per spark
	// layer), and drops the ones that no longer match.
	public static void Refresh(CharacterAssetController asset)
	{
		if (asset == null || asset.m_BoneAnimation == null)
		{
			return;
		}
		var wanted = new List<Entry>();
		var entries = Config().entries;
		if (entries != null)
		{
			foreach (var entry in entries)
			{
				if (!Matches(entry, asset))
				{
					continue;
				}
				// a game entry stands alone on its slot; Forge entries (with "local") may stack
				if (entry.local == null || entry.local.Length < 2)
				{
					if (wanted.Exists(e => e.slot == entry.slot))
					{
						continue;
					}
				}
				wanted.Add(entry);
			}
		}
		var anchor = asset.BodyCenter != null ? asset.BodyCenter : asset.transform;
		foreach (var spark in asset.GetComponents<FuseSpark>())
		{
			if (spark.m_Entry == null || !wanted.Contains(spark.m_Entry))
			{
				Destroy(spark);
				continue;
			}
			spark.Setup(asset.m_BoneAnimation, anchor, spark.m_Entry, asset.ShownTexture(spark.m_Entry.slot));
			wanted.Remove(spark.m_Entry);
		}
		foreach (var entry in wanted)
		{
			asset.gameObject.AddComponent<FuseSpark>().Setup(asset.m_BoneAnimation, anchor, entry, asset.ShownTexture(entry.slot));
		}
		var sparks = asset.GetComponents<FuseSpark>();
		foreach (var spark in sparks)
		{
			spark.m_DrawsFront = spark.m_Entry != null && !Array.Exists(sparks, o => o != spark && o.m_Entry != null && o.m_Entry.slot == spark.m_Entry.slot && o.m_Entry.order > spark.m_Entry.order);
		}
	}

	private void Setup(SmoothMoves.BoneAnimation animation, Transform depthAnchor, Entry entry, string textureName)
	{
		m_Animation = animation;
		m_DepthAnchor = depthAnchor;
		if (m_Entry != null && m_Entry.cover != entry.cover)
		{
			DropCover();
		}
		m_Entry = entry;
		m_TextureName = string.IsNullOrEmpty(textureName) ? entry.texture : textureName;
		m_Seed = UnityEngine.Random.value * ClipFrames / ClipFps;
	}

	private void Build()
	{
		m_OuterRenderer = MakeRenderer("FuseSpark_Outer", OuterSprite());
		m_InnerRenderer = MakeRenderer("FuseSpark_Inner", InnerSprite());
	}

	private SpriteRenderer MakeRenderer(string name, Sprite sprite)
	{
		// not parented to the rig: the spark keeps its own size/angle whatever the bone does
		var go = new GameObject(name);
		go.hideFlags = HideFlags.DontSave;
		var renderer = go.AddComponent<SpriteRenderer>();
		var material = SparkMaterial();
		if (material != null)
		{
			renderer.sharedMaterial = material;
		}
		renderer.sprite = sprite;
		return renderer;
	}

	// ---- shared with other drawers of the spark (ForgeProjectileAddons: a Forge projectile's spark)

	public static Sprite OuterSprite()
	{
		return s_Outer != null ? s_Outer : (s_Outer = LoadSprite(Config().outer));
	}

	public static Sprite InnerSprite()
	{
		return s_Inner != null ? s_Inner : (s_Inner = LoadSprite(Config().inner));
	}

	// The stars' material: marks the stencil where they draw, for a cover drawn over them (Hidden/FuseSpark/Cover).
	public static Material SparkMaterial()
	{
		if (s_SparkMaterial == null)
		{
			var shader = Shader.Find("Hidden/FuseSpark/Spark");
			s_SparkMaterial = shader != null ? new Material(shader) : null;
		}
		return s_SparkMaterial;
	}

	// The PigBomb Idle clip at a time (seconds): the outer star's scale and turn (degrees), the inner star's pulse.
	public static void Pose(float time, out Vector2 outerScale, out float angle, out float innerScale)
	{
		var frame = Mathf.Repeat(time * ClipFps, ClipFrames);
		outerScale = Sample2(OuterScaleKeys, frame);
		angle = Sample1(OuterRotationKeys, 2, frame);
		innerScale = Sample1(InnerImageScaleKeys, 2, frame);
	}

	public static float LoopSeconds
	{
		get { return ClipFrames / ClipFps; }
	}

	private void OnDestroy()
	{
		if (m_OuterRenderer != null)
		{
			Destroy(m_OuterRenderer.gameObject);
		}
		if (m_InnerRenderer != null)
		{
			Destroy(m_InnerRenderer.gameObject);
		}
		DropCover();
		m_Front.Destroy();
	}

	private void DropCover()
	{
		if (m_Cover != null)
		{
			Destroy(m_Cover.GetComponent<MeshRenderer>().sharedMaterial);
			Destroy(m_CoverMesh);
			Destroy(m_Cover);
		}
		m_Cover = null;
		m_CoverMesh = null;
		m_CoverTexture = null;
	}

	// The slot's art above the spark, drawn where the spark's stars are (stencil) and nowhere else.
	private void PlaceCover(Transform sprite, float depth)
	{
		if (string.IsNullOrEmpty(m_Entry.cover))
		{
			return;
		}
		if (m_Cover == null)
		{
			m_CoverTexture = Resources.Load<Texture2D>(m_Entry.cover);
			var shader = Shader.Find("Hidden/FuseSpark/Cover");
			if (m_CoverTexture == null || shader == null)
			{
				return;
			}
			m_Cover = new GameObject("FuseSparkCover");
			m_Cover.hideFlags = HideFlags.DontSave;
			m_Cover.layer = gameObject.layer;
			m_CoverMesh = new Mesh { name = "FuseSparkCover" };
			m_CoverMesh.MarkDynamic();
			m_Cover.AddComponent<MeshFilter>().sharedMesh = m_CoverMesh;
			m_Cover.AddComponent<MeshRenderer>().sharedMaterial = new Material(shader) { mainTexture = m_CoverTexture };
		}
		if (!m_Cover.activeSelf)
		{
			m_Cover.SetActive(true);
		}
		var pivot = m_Entry.coverPivot != null && m_Entry.coverPivot.Length >= 2 ? new Vector3(m_Entry.coverPivot[0], m_Entry.coverPivot[1], 0f) : Vector3.zero;
		var size = new Vector3(m_CoverTexture.width, m_CoverTexture.height, 0f);
		var centre = -Vector3.Scale(pivot, size);
		var corners = new Vector3[4];
		var index = 0;
		foreach (var v in new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) })
		{
			var world = sprite.TransformPoint(centre + Vector3.Scale(v, size));
			corners[index++] = new Vector3(world.x, world.y, depth);
		}
		m_CoverMesh.Clear();
		m_CoverMesh.vertices = corners;
		m_CoverMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
		m_CoverMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
		m_CoverMesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
		m_CoverMesh.RecalculateBounds();
	}

	private void OnDisable()
	{
		Show(false);
	}

	private void Show(bool show)
	{
		if (m_OuterRenderer != null)
		{
			m_OuterRenderer.enabled = show;
		}
		if (m_InnerRenderer != null)
		{
			m_InnerRenderer.enabled = show;
		}
		if (!show && m_Cover != null)
		{
			m_Cover.SetActive(false);
		}
		if (!show)
		{
			m_Front.Hide();
		}
	}

	private Transform SpriteNode()
	{
		var bone = m_Entry.slot;
		if (m_Animation.IsBoneHidden(bone))
		{
			return null;
		}
		var transform = m_Animation.GetBoneTransform(bone);
		if (transform == null)
		{
			return null;
		}
		var sprite = transform.Find(bone + "_Sprite");
		return sprite != null ? sprite : transform;
	}

	// The fuse tip in the bone sprite's local space: texture pixel (x, y down) sits at
	// (x - w/2, h/2 - y) - pivot * size, the pivot being the atlas' default pivot offset for the texture.
	private bool TipInSprite(out Vector3 local, out float texelScale)
	{
		local = Vector3.zero;
		texelScale = 1f;
		if (m_Entry.local != null && m_Entry.local.Length >= 2)
		{
			local = new Vector3(m_Entry.local[0], m_Entry.local[1], 0f);
			return true;
		}
		if (m_Entry.tip == null || m_Entry.tip.Length < 2)
		{
			return false;
		}
		var w = m_Entry.size != null && m_Entry.size.Length >= 2 ? m_Entry.size[0] : 0f;
		var h = m_Entry.size != null && m_Entry.size.Length >= 2 ? m_Entry.size[1] : 0f;
		var pivot = Vector2.zero;
		foreach (var atlas in m_Animation.textureAtlases)
		{
			if (atlas == null)
			{
				continue;
			}
			var index = atlas.textureNames.IndexOf(m_TextureName);
			if (index < 0)
			{
				continue;
			}
			if (index < atlas.defaultPivotOffsets.Count)
			{
				pivot = atlas.defaultPivotOffsets[index];
			}
			if (index < atlas.textureSizes.Count && w > 0f)
			{
				// the atlas may hold the texture at another size: scale the config's pixels to it
				texelScale = atlas.textureSizes[index].x / w;
				w = atlas.textureSizes[index].x;
				h = atlas.textureSizes[index].y;
			}
			break;
		}
		if (w <= 0f || h <= 0f)
		{
			return false;
		}
		var x = m_Entry.tip[0] * texelScale;
		var y = m_Entry.tip[1] * texelScale;
		local = new Vector3(x - w * 0.5f - pivot.x * w, h * 0.5f - y - pivot.y * h, 0f);
		return true;
	}

	private void LateUpdate()
	{
		if (m_Animation == null || m_Entry == null)
		{
			Destroy(this);
			return;
		}
		var sprite = m_Animation.gameObject.activeInHierarchy ? SpriteNode() : null;
		Vector3 local;
		float texelScale;
		if (sprite == null || !TipInSprite(out local, out texelScale))
		{
			Show(false);
			return;
		}
		if (m_OuterRenderer == null || m_InnerRenderer == null)
		{
			Build();
		}
		var ex = sprite.TransformVector(Vector3.right);
		var ey = sprite.TransformVector(Vector3.up);
		var unit = 0.5f * (((Vector2)ex).magnitude + ((Vector2)ey).magnitude);
		if (unit < 1e-6f)
		{
			Show(false);
			return;
		}
		Show(true);
		Vector2 outerScale;
		float angle, innerScale;
		Pose(Time.time + m_Seed, out outerScale, out angle, out innerScale);
		var mirrored = ex.x * ey.y - ex.y * ey.x < 0f;
		if (mirrored)
		{
			angle = -angle;
		}
		var world = sprite.TransformPoint(local);
		// in front of the whole character: the gear's own art (the fuse) never hides its spark; a spark higher in the
		// slot's stack (order) and its cover in front of the ones below
		var front = (m_DepthAnchor != null ? m_DepthAnchor : transform).position.z - 2f;
		var depth = front - 0.12f * Mathf.Clamp(m_Entry.order, 0, 8);
		var size = unit * m_Entry.scale * texelScale;
		Place(m_OuterRenderer, world, depth, size * outerScale, angle);
		Place(m_InnerRenderer, world, depth - 0.01f, size * outerScale * innerScale, angle);
		PlaceCover(sprite, depth - 0.1f);
		// then the character's bones in front of the gear's bone, in front of every spark
		if (m_DrawsFront)
		{
			m_Front.Place(m_Animation, m_Entry.slot, front - 1.2f, gameObject.layer);
		}
		else
		{
			m_Front.Hide();
		}
	}

	// SmoothMoves keys with flat tangents: each segment eases in and out (cubic Hermite, zero slopes).
	private static float Ease(float from, float to, float u)
	{
		return from + (to - from) * u * u * (3f - 2f * u);
	}

	private static int Segment(float[] keys, int stride, float frame, out float u)
	{
		var count = keys.Length / stride;
		for (var i = 0; i < count - 1; i++)
		{
			var f0 = keys[i * stride];
			var f1 = keys[(i + 1) * stride];
			if (frame <= f1)
			{
				u = f1 > f0 ? Mathf.Clamp01((frame - f0) / (f1 - f0)) : 1f;
				return i;
			}
		}
		u = 1f;
		return Mathf.Max(0, count - 2);
	}

	private static float Sample1(float[] keys, int stride, float frame)
	{
		float u;
		var i = Segment(keys, stride, frame, out u);
		return Ease(keys[i * stride + 1], keys[(i + 1) * stride + 1], u);
	}

	private static Vector2 Sample2(float[] keys, float frame)
	{
		float u;
		var i = Segment(keys, 3, frame, out u);
		return new Vector2(Ease(keys[i * 3 + 1], keys[(i + 1) * 3 + 1], u), Ease(keys[i * 3 + 2], keys[(i + 1) * 3 + 2], u));
	}

	private static void Place(SpriteRenderer renderer, Vector3 world, float depth, Vector2 scale, float angle)
	{
		var t = renderer.transform;
		t.position = new Vector3(world.x, world.y, depth);
		t.rotation = Quaternion.Euler(0f, 0f, angle);
		t.localScale = new Vector3(scale.x, scale.y, 1f);
	}
}
