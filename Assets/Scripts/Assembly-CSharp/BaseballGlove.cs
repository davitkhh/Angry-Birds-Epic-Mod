using System.Collections.Generic;
using ABH.GameDatas.Interfaces;

// A main hand that closes when it strikes: while its owner runs up for a melee attack, or from the start of a ranged
// attack, the MainHand bone shows "<texture>_Clenched" instead of its usual texture, and goes back to it after the impact. Any main hand whose
// texture X has an X_Clenched texture in the rig's atlases does this; the first is Bomb's baseball glove
// (MainHand_BaseballGlove + _Clenched, swap-only atlas BlackBird_Atlas_Glove, art in ArtSource/BaseballGlove).
//
// Hooks (AttackSkillTemplate): Clench on the attack clip's "Movement" trigger of a melee attack (the run-up), or right
// before a ranged attack's clip plays; Release on its "Impact" trigger, and again once the melee wait / ranged clip is
// over (an attack whose clip never fires Impact).
// CharacterControllerBattleGroundBase.PlayGoToBasePosition also releases, so a glove never stays shut.
public static class BaseballGlove
{
	public const string Bone = "MainHand";
	public const string Suffix = "_Clenched";

	private static readonly HashSet<CharacterAssetController> Clenched = new HashSet<CharacterAssetController>();

	private static CharacterAssetController AssetOf(ICombatant combatant)
	{
		if (combatant == null || combatant.CombatantView == null)
		{
			return null;
		}
		return combatant.CombatantView.m_AssetController;
	}

	public static void Clench(ICombatant combatant)
	{
		Clench(AssetOf(combatant));
	}

	public static void Clench(CharacterAssetController asset)
	{
		if (asset == null || asset.HasNoBoneAnimation || Clenched.Contains(asset))
		{
			return;
		}
		var shown = asset.ShownTexture(Bone);
		if (string.IsNullOrEmpty(shown) || shown.EndsWith(Suffix) || !asset.HasRigTexture(shown + Suffix))
		{
			return;
		}
		asset.ForgeShowTexture(Bone, shown + Suffix);
		Clenched.Add(asset);
	}

	public static void Release(ICombatant combatant)
	{
		Release(AssetOf(combatant));
	}

	public static void Release(CharacterAssetController asset)
	{
		if (asset == null || !Clenched.Remove(asset))
		{
			return;
		}
		if (!asset.HasNoBoneAnimation)
		{
			// null = the bone's usual (equipped) texture again
			asset.ForgeShowTexture(Bone, null);
		}
	}
}
