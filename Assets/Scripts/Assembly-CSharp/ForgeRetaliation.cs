using System.Collections.Generic;
using ABH.GameDatas.Battle;
using ABH.GameDatas.Interfaces;

// Combatant Forge "It hurts an attacker" effects (timing ForgeEffectExtras.TimingRetaliate): when a passive's or
// blessing's effect damages an attacker (BattleService: Ironclad recoil, Thorn, Itching Pierce...), the effects its
// skill lists for that timing play: Origin = the effect's caster, Target = the attacker it hurt. An effect marked
// onlySelf plays only when the caster put it on itself (a blessing on an ally doesn't count). Sprite changes on Origin
// make the caster's art react, e.g. the Cactus Knight's needles shooting out.
public static class ForgeRetaliation
{
	public static void Hurt(BattleEffectGameData effect, ICombatant attacker)
	{
		if (effect == null || effect.m_Source == null || attacker == null)
		{
			return;
		}
		VisualEffectSetting setting;
		if (!ForgeSkillEffects.TryGet(effect.m_SkillIdent, out setting))
		{
			return;
		}
		var caster = effect.m_Source;
		var view = caster.CombatantView != null ? caster.CombatantView : attacker.CombatantView;
		if (view == null || view.m_BattleMgr == null)
		{
			return;
		}
		foreach (var visualEffect in setting.VisualEffects)
		{
			if ((int)visualEffect.SpawnTiming != ForgeEffectExtras.TimingRetaliate)
			{
				continue;
			}
			var extras = ForgeEffectExtras.Parse(visualEffect);
			if (extras != null && extras.onlySelf && effect.m_Source != effect.m_Target)
			{
				continue;
			}
			view.m_BattleMgr.InstantiateEffect(caster, visualEffect, setting, new List<ICombatant> { attacker }, false);
		}
	}
}
