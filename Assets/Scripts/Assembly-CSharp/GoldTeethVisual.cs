using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas;
using SmoothMoves;
using UnityEngine;

// Gold tooth trinket look: a bird wearing N gold teeth swaps every beak texture X for "X" + "Gold" + N, when the rig
// has it (swap-only <Rig>_Atlas_GoldTeeth atlases, built by ArtSource/BirdGoldTeeth/bird_gold_teeth.py). Beaks that
// don't show the mouth (closed, Surprised...) have no variant and stay as they are.
// Run by CharacterAssetController.SetEquipment (battle, world map, camp, bird manager) and by Refresh after the
// trinket UI changes a bird's teeth.
public class GoldTeethVisual : MonoBehaviour
{
	public const string Suffix = "Gold";

	private readonly List<string> m_SwappedBones = new List<string>();

	public static void Apply(CharacterAssetController controller)
	{
		if (controller == null || controller.HasNoBoneAnimation || controller.m_BoneAnimation == null)
		{
			return;
		}
		var bird = controller.CharacterModel as BirdGameData;
		var count = GoldTeeth.Count(bird);
		var visual = controller.GetComponent<GoldTeethVisual>();
		if (visual == null)
		{
			if (count <= 0)
			{
				return;
			}
			visual = controller.gameObject.AddComponent<GoldTeethVisual>();
		}
		visual.Swap(controller.m_BoneAnimation, count);
	}

	// Re-applies the look on every character showing this bird (call after its gold tooth count changed).
	public static void Refresh(BirdGameData bird)
	{
		if (bird == null)
		{
			return;
		}
		foreach (var controller in FindObjectsOfType<CharacterAssetController>())
		{
			if (controller.CharacterModel == bird)
			{
				Apply(controller);
			}
		}
	}

	private void Swap(BoneAnimation boneAnimation, int count)
	{
		foreach (var bone in m_SwappedBones)
		{
			boneAnimation.RestoreBoneTexture(bone);
		}
		m_SwappedBones.Clear();
		if (count <= 0)
		{
			return;
		}
		var suffix = Suffix + count;
		var atlases = boneAnimation.textureAtlases.Where(a => a != null).ToList();
		foreach (var bone in boneAnimation.mBoneSource)
		{
			var guids = boneAnimation.triggerFrames.Select(f => f.GetTriggerFrameBone(bone.boneNodeIndex)).Where(b => b != null && !string.IsNullOrEmpty(b.originalTextureGUID)).Select(b => b.originalTextureGUID).Distinct();
			// A bone moves to the gold atlas only as a whole: SmoothMoves swaps the material just on trigger frames with
			// a ChangeMaterial event, and mid-clip beak changes are ChangeTexture-only. A beak texture left in the
			// original atlas would make those frames draw gold-atlas UVs with the original material (a cropped piece
			// of the wrong atlas). So every texture of the bone needs its variant (closed beaks are plain copies).
			var swaps = new List<string[]>();
			var complete = true;
			foreach (var guid in guids)
			{
				var originalAtlas = atlases.FirstOrDefault(a => a.GetTextureIndex(guid) != -1);
				if (originalAtlas == null)
				{
					continue;
				}
				var originalName = originalAtlas.textureNames[originalAtlas.GetTextureIndex(guid)];
				var variantAtlas = atlases.FirstOrDefault(a => a.textureNames.Contains(originalName + suffix));
				if (variantAtlas == null)
				{
					complete = false;
					continue;
				}
				swaps.Add(new[] { originalAtlas.name, originalName, variantAtlas.name, originalName + suffix });
			}
			if (swaps.Count == 0)
			{
				continue;
			}
			if (!complete)
			{
				Debug.LogWarning("GoldTeethVisual: " + bone.boneName + " of " + name + " has textures without a " + suffix + " variant; left unswapped");
				continue;
			}
			foreach (var swap in swaps)
			{
				boneAnimation.SwapBoneTexture(bone.boneName, swap[0], swap[1], swap[2], swap[3]);
			}
			m_SwappedBones.Add(bone.boneName);
		}
	}
}
