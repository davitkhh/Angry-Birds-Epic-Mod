using System.Collections.Generic;
using ABH.GameDatas.Interfaces;

namespace ABH.GameDatas.Battle
{
	// How the hit being dealt reaches its target.
	public enum HitContact
	{
		// Anything else: splash and explosions (a projectile that lands on the side's centre), chains and collateral
		// hits without a projectile (melee, spells), damage over time...
		None = 0,
		// A melee attack (the attacker walks up to its target)
		Melee = 1,
		// A projectile that flies into the target itself (one target, or a Forge shot aimed at each target), also when
		// it ricochets or chains on into another enemy (Ricochet)
		Projectile = 2
	}

	// Retaliation that shows the thorn ring (thorns) only hurts melee attackers; one that shows the shock shield hurts
	// melee attackers and projectiles that hit the owner directly. Decided by the effect's visuals, so every
	// retaliation that uses them (now or later) follows the same rule. Other retaliations (reflect emblems, the dark
	// energy shield...) hurt every attacker, as before.
	//
	// An attack sets the contact around the call that runs its target's OnReceiveDamage effects (BattleService
	// ApplyEffectsOnTriggerType, where the retaliation handlers run); every other caller leaves it at None.
	public static class RetaliationContact
	{
		public enum Visual
		{
			Other,
			Thorns,
			ShockShield
		}

		// The lasting/triggered effects whose prefab marks a retaliation as thorns or shock shield
		private static readonly string[] ThornPrefabs =
		{
			"SkillFX_Blessing_ThornShield",
			"SkillFX_Blessing_RoseShield",
			"SkillFX_BannerEffect_SpikySpike"
		};

		private const string ShockShieldPrefab = "SkillFX_Blessing_ShockShield";

		private static readonly Dictionary<string, Visual> s_VisualByIdent = new Dictionary<string, Visual>();

		private static HitContact s_Contact;

		private static ICombatant s_Attacker;

		private static ICombatant s_Defender;

		public struct Scope
		{
			public HitContact Contact;

			public ICombatant Attacker;

			public ICombatant Defender;
		}

		// Sets the contact of attacker's hit on defender (attacker null: whoever hits it, for code that doesn't know the
		// attacker, like a ricochet landing); hand the result to End once its OnReceiveDamage effects ran
		public static Scope Begin(HitContact contact, ICombatant attacker, ICombatant defender)
		{
			var previous = new Scope { Contact = s_Contact, Attacker = s_Attacker, Defender = s_Defender };
			s_Contact = contact;
			s_Attacker = attacker;
			s_Defender = defender;
			return previous;
		}

		public static void End(Scope previous)
		{
			s_Contact = previous.Contact;
			s_Attacker = previous.Attacker;
			s_Defender = previous.Defender;
		}

		// The contact of attacker's current hit on defender (None outside an attack's scope)
		public static HitContact Of(ICombatant attacker, ICombatant defender)
		{
			return (s_Attacker == null || attacker == s_Attacker) && defender == s_Defender && defender != null ? s_Contact : HitContact.None;
		}

		public static Visual VisualOf(BattleEffectGameData data)
		{
			if (data == null || string.IsNullOrEmpty(data.m_EffectIdent))
			{
				return Visual.Other;
			}
			Visual visual;
			if (s_VisualByIdent.TryGetValue(data.m_EffectIdent, out visual))
			{
				return visual;
			}
			var balancing = DIContainerLogic.GetVisualEffectsBalancing();
			if (balancing == null)
			{
				return Visual.Other;
			}
			visual = Visual.Other;
			VisualEffectSetting setting;
			if (balancing.TryGetVisualEffectSetting(data.m_EffectIdent, out setting) && setting != null && setting.VisualEffects != null)
			{
				foreach (var effect in setting.VisualEffects)
				{
					if (effect == null || string.IsNullOrEmpty(effect.PrefabName))
					{
						continue;
					}
					if (System.Array.IndexOf(ThornPrefabs, effect.PrefabName) >= 0)
					{
						visual = Visual.Thorns;
						break;
					}
					if (effect.PrefabName == ShockShieldPrefab)
					{
						visual = Visual.ShockShield;
					}
				}
			}
			s_VisualByIdent[data.m_EffectIdent] = visual;
			return visual;
		}

		// Whether the retaliation effect data (on defender) reaches attacker's current hit
		public static bool Reaches(BattleEffectGameData data, ICombatant defender, ICombatant attacker)
		{
			if (attacker == null || attacker == defender)
			{
				return true;
			}
			switch (VisualOf(data))
			{
				case Visual.Thorns:
					return Of(attacker, defender) == HitContact.Melee;
				case Visual.ShockShield:
					var contact = Of(attacker, defender);
					return contact == HitContact.Melee || contact == HitContact.Projectile;
				default:
					return true;
			}
		}
	}
}
