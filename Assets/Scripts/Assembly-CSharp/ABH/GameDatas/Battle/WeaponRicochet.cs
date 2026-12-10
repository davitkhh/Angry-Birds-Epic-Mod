using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;

namespace ABH.GameDatas.Battle
{
	// A weapon whose attacks bounce on to other enemies (EquipmentBalancingData.WeaponAttributes of the main hand):
	//   ricochet_hits             after each attack hit, the shot bounces on to this many other living enemies (random,
	//                             never the same one twice), each taking the hit's damage again
	//   ricochet_damage_percent   how much of the hit's damage each bounce deals (%); default 100
	// The bounce is the hit's attack value (after perks, charges and the attacker's modifiers); each enemy it reaches
	// answers it with its own damage-received effects. Class attack skills only, never rage. With a projectile the
	// bounce flies enemy to enemy before it lands (Ricochet); AttackSkillTemplate.HitWeaponRicochets does the hits.
	// First weapon: Bomb's baseball (bird_weapon_black_baseball).
	public static class WeaponRicochet
	{
		public const string HitsKey = "ricochet_hits";

		public const string DamageKey = "ricochet_damage_percent";

		public static int Hits(ICombatant combatant)
		{
			float value;
			return Ammo.GetAttributes(combatant).TryGetValue(HitsKey, out value) ? (int)value : 0;
		}

		public static float DamageFactor(ICombatant combatant)
		{
			float value;
			return (Ammo.GetAttributes(combatant).TryGetValue(DamageKey, out value) ? value : 100f) / 100f;
		}

		// Enemies a bounce off target can reach.
		public static List<ICombatant> Candidates(BattleGameData battle, ICombatant source, ICombatant target)
		{
			return battle.m_CombatantsByInitiative.Where(c => c != null && c != target && c.CombatantFaction != source.CombatantFaction && c.IsParticipating && c.IsAlive && !c.IsBanner).ToList();
		}

		// Picks the enemies the bounces go to, in order (from target to the first, from there to the next, ...).
		public static List<ICombatant> Pick(BattleGameData battle, ICombatant source, ICombatant target)
		{
			var picked = new List<ICombatant>();
			var pool = Candidates(battle, source, target);
			for (var i = Hits(source); i > 0 && pool.Count > 0; i--)
			{
				var next = pool[UnityEngine.Random.Range(0, pool.Count)];
				pool.Remove(next);
				picked.Add(next);
			}
			return picked;
		}

		// Health bar preview: every other enemy may be one the bounces reach.
		public static void Preview(HealthPreviewContext ctx, ICombatant target, float attackValue, int hits, float chance)
		{
			var n = Hits(ctx.Source);
			if (n <= 0 || attackValue <= 0f)
			{
				return;
			}
			var others = ctx.Battle.m_CombatantsByInitiative.Where(c => c != null && c != target && c.CombatantFaction != ctx.Source.CombatantFaction && c.IsAlive && !c.IsBanner && c.CombatantView != null).ToList();
			if (others.Count == 0)
			{
				return;
			}
			var reach = (float)System.Math.Min(n, others.Count) / others.Count;
			foreach (var other in others)
			{
				ctx.AddHit(other, attackValue * DamageFactor(ctx.Source), hits, false, chance * reach);
			}
		}
	}
}
