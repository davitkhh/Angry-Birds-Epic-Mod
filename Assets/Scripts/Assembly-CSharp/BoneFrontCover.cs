using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Combatant Forge add-ons (a fuse spark, bells, eye beams) draw in front of the whole character, so their own slot's art
// never hides them. Their own covers redraw the slot's layers above them; this one redraws the bones SmoothMoves draws
// in front of the add-on's bone (an eye over the headgear the spark is on), so those hide the add-on as they do in the
// Forge's preview.
//
// SmoothMoves draws the rig as one skinned mesh, one quad per bone, sorted back to front (BoneAnimation._meshQuads,
// SortMeshQuadDepthDescending). Each frame the rig is baked (SkinnedMeshRenderer.BakeMesh) and the quads after the add-on
// bone's quad are copied into this mesh, with the rig's own textures, at the given depth (in front of the add-on).
// The shader decides where it shows: a stencil cover draws only on the add-on's pixels (Hidden/FuseSpark/Cover,
// Hidden/ScytheBells/Cover); a plain one (eye beams) redraws the front bones outright.
public class BoneFrontCover
{
	private static FieldInfo s_Quads;
	private static FieldInfo s_QuadCount;
	private static FieldInfo s_QuadBone;
	private static FieldInfo s_BoneNode;
	private static FieldInfo s_Vertices;
	private static bool s_Reflected;
	private static Mesh s_Baked;

	private readonly string m_ShaderName;
	private readonly int m_RenderQueue;
	private Shader m_Shader;
	private GameObject m_Object;
	private Mesh m_Mesh;
	private MeshRenderer m_Renderer;
	private readonly Dictionary<Texture, Material> m_Materials = new Dictionary<Texture, Material>();
	private readonly List<Material> m_Used = new List<Material>();
	private readonly List<int> m_Triangles = new List<int>();
	private bool[] m_Front = new bool[0];
	private Vector3[] m_World = new Vector3[0];

	// The world position of a vertex from SkinnedMeshRenderer.BakeMesh(mesh, true). Unity bakes the scale's size but not
	// its sign, so a mirrored rig (a pig on the player's side, flipped by its character's -1 x) comes out reversed unless
	// the sign is put back. Measured in the editor (2026-12-01, BakeMeshProbe): right for flipped and unflipped rigs.
	public static Vector3 BakedToWorld(Transform renderer, Vector3 baked)
	{
		var lossy = renderer.lossyScale;
		return renderer.position + renderer.rotation * new Vector3(lossy.x < 0f ? -baked.x : baked.x, lossy.y < 0f ? -baked.y : baked.y, baked.z);
	}

	// renderQueue < 0: the shader's own
	public BoneFrontCover(string shaderName, int renderQueue = -1)
	{
		m_ShaderName = shaderName;
		m_RenderQueue = renderQueue;
	}

	private static bool Reflect()
	{
		if (s_Reflected)
		{
			return s_Quads != null && s_QuadBone != null && s_BoneNode != null && s_Vertices != null;
		}
		s_Reflected = true;
		const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
		var type = typeof(SmoothMoves.BoneAnimation);
		s_Quads = type.GetField("_meshQuads", any);
		s_QuadCount = type.GetField("_meshQuadCount", any);
		var quadType = type.Assembly.GetType("SmoothMoves.MeshQuad");
		var boneQuadType = type.Assembly.GetType("SmoothMoves.BoneQuad");
		s_QuadBone = quadType != null ? quadType.GetField("boneQuad", any) : null;
		s_BoneNode = boneQuadType != null ? boneQuadType.GetField("boneNodeIndex", any) : null;
		s_Vertices = boneQuadType != null ? boneQuadType.GetField("vertexIndices", any) : null;
		if (s_Quads == null || s_QuadBone == null || s_BoneNode == null || s_Vertices == null)
		{
			Debug.LogWarning("BoneFrontCover: SmoothMoves' mesh quads aren't readable; add-ons won't be hidden by bones in front of them");
			return false;
		}
		return true;
	}

	// Redraws the bones in front of boneName at world depth z (nearer the camera than the add-on). False (and hidden)
	// when there's nothing in front or the rig can't be read.
	public bool Place(SmoothMoves.BoneAnimation animation, string boneName, float z, int layer)
	{
		if (animation == null || !Reflect() || !Collect(animation, boneName))
		{
			Hide();
			return false;
		}
		var skinned = RendererOf(animation);
		if (skinned == null)
		{
			Hide();
			return false;
		}
		if (s_Baked == null)
		{
			s_Baked = new Mesh { name = "BoneFrontCoverBake" };
		}
		skinned.BakeMesh(s_Baked, true);
		var shared = skinned.sharedMesh;
		var baked = s_Baked.vertices;
		if (baked.Length != m_Front.Length)
		{
			Hide();
			return false;
		}
		if (m_World.Length != baked.Length)
		{
			m_World = new Vector3[baked.Length];
		}
		for (var v = 0; v < baked.Length; v++)
		{
			var p = BakedToWorld(skinned.transform, baked[v]);
			m_World[v] = new Vector3(p.x, p.y, z);
		}
		if (!Build(layer))
		{
			return false;
		}
		m_Mesh.Clear();
		m_Mesh.vertices = m_World;
		m_Mesh.uv = shared.uv;
		var colors = shared.colors;
		if (colors != null && colors.Length == m_World.Length)
		{
			m_Mesh.colors = colors;
		}
		m_Used.Clear();
		var materials = skinned.sharedMaterials;
		var sub = new List<int[]>();
		for (var s = 0; s < shared.subMeshCount && s < materials.Length; s++)
		{
			var triangles = shared.GetTriangles(s);
			m_Triangles.Clear();
			for (var t = 0; t + 2 < triangles.Length; t += 3)
			{
				if (m_Front[triangles[t]])
				{
					m_Triangles.Add(triangles[t]);
					m_Triangles.Add(triangles[t + 1]);
					m_Triangles.Add(triangles[t + 2]);
				}
			}
			var texture = materials[s] != null ? materials[s].mainTexture : null;
			if (m_Triangles.Count == 0 || texture == null)
			{
				continue;
			}
			sub.Add(m_Triangles.ToArray());
			m_Used.Add(MaterialFor(texture));
		}
		if (sub.Count == 0)
		{
			Hide();
			return false;
		}
		m_Mesh.subMeshCount = sub.Count;
		for (var s = 0; s < sub.Count; s++)
		{
			m_Mesh.SetTriangles(sub[s], s, false);
		}
		m_Mesh.RecalculateBounds();
		m_Renderer.sharedMaterials = m_Used.ToArray();
		if (!m_Object.activeSelf)
		{
			m_Object.SetActive(true);
		}
		return true;
	}

	// Marks the vertices of the quads SmoothMoves draws after (in front of) the bone's quad.
	private bool Collect(SmoothMoves.BoneAnimation animation, string boneName)
	{
		var node = -1;
		foreach (var bone in animation.mBoneSource)
		{
			if (bone.boneName == boneName)
			{
				node = bone.boneNodeIndex;
				break;
			}
		}
		var quads = s_Quads.GetValue(animation) as IList;
		var mesh = animation.mMesh;
		if (node < 0 || quads == null || mesh == null)
		{
			return false;
		}
		var count = quads.Count;
		if (s_QuadCount != null)
		{
			var value = s_QuadCount.GetValue(animation);
			if (value is int)
			{
				count = Mathf.Min(count, (int)value);
			}
		}
		var vertexCount = mesh.vertexCount;
		if (m_Front.Length != vertexCount)
		{
			m_Front = new bool[vertexCount];
		}
		else
		{
			System.Array.Clear(m_Front, 0, m_Front.Length);
		}
		var found = false;
		var any = false;
		for (var i = 0; i < count; i++)
		{
			var quad = quads[i];
			var boneQuad = quad != null ? s_QuadBone.GetValue(quad) : null;
			if (boneQuad == null)
			{
				continue;
			}
			if (!found)
			{
				found = System.Convert.ToInt32(s_BoneNode.GetValue(boneQuad)) == node;
				continue;
			}
			var vertices = s_Vertices.GetValue(boneQuad) as IEnumerable;
			if (vertices == null)
			{
				continue;
			}
			foreach (var item in vertices)
			{
				var v = System.Convert.ToInt32(item);
				if (v >= 0 && v < vertexCount)
				{
					m_Front[v] = true;
					any = true;
				}
			}
		}
		return found && any;
	}

	private static SkinnedMeshRenderer RendererOf(SmoothMoves.BoneAnimation animation)
	{
		foreach (var renderer in animation.GetComponentsInChildren<SkinnedMeshRenderer>())
		{
			if (renderer.sharedMesh == animation.mMesh && renderer.enabled && renderer.gameObject.activeInHierarchy)
			{
				return renderer;
			}
		}
		return null;
	}

	private bool Build(int layer)
	{
		if (m_Object != null)
		{
			m_Object.layer = layer;
			return true;
		}
		m_Shader = Shader.Find(m_ShaderName) ?? Shader.Find("Sprites/Default");
		if (m_Shader == null)
		{
			return false;
		}
		m_Object = new GameObject("BoneFrontCover");
		m_Object.hideFlags = HideFlags.DontSave;
		m_Object.layer = layer;
		m_Mesh = new Mesh { name = "BoneFrontCover" };
		m_Mesh.MarkDynamic();
		m_Object.AddComponent<MeshFilter>().sharedMesh = m_Mesh;
		m_Renderer = m_Object.AddComponent<MeshRenderer>();
		m_Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		m_Renderer.receiveShadows = false;
		return true;
	}

	private Material MaterialFor(Texture texture)
	{
		Material material;
		if (!m_Materials.TryGetValue(texture, out material) || material == null)
		{
			material = new Material(m_Shader) { mainTexture = texture };
			if (m_RenderQueue >= 0)
			{
				material.renderQueue = m_RenderQueue;
			}
			m_Materials[texture] = material;
		}
		return material;
	}

	public void Hide()
	{
		if (m_Object != null && m_Object.activeSelf)
		{
			m_Object.SetActive(false);
		}
	}

	public void Destroy()
	{
		foreach (var material in m_Materials.Values)
		{
			if (material != null)
			{
				Object.Destroy(material);
			}
		}
		m_Materials.Clear();
		if (m_Mesh != null)
		{
			Object.Destroy(m_Mesh);
		}
		if (m_Object != null)
		{
			Object.Destroy(m_Object);
		}
		m_Mesh = null;
		m_Object = null;
	}
}
