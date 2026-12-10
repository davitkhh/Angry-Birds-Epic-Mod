using System.Collections.Generic;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Models.Generic;

namespace ABH.GameDatas.Battle.Skills
{
	// Ironclad (IgnoreDamage, lower_or_higher -1) whose attackers also get hurt: a hit under the threshold is halved and
	// the attacker takes recoil_percent of that hit back (Values[1]) plus recoil_health_percent of the owner's max health
	// (Values[2], fixed when the passive is applied) (BattleService IgnoreDamageIfLower -> IroncladRecoil).
	public class IroncladThorns : IgnoreDamage
	{
		private float m_RecoilPercent;

		private float m_RecoilHealthPercent;

		private ICombatant m_Owner;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			model.SkillParameters.TryGetValue("recoil_percent", out m_RecoilPercent);
			model.SkillParameters.TryGetValue("recoil_health_percent", out m_RecoilHealthPercent);
		}

		public override void DoActionInstant(BattleGameData battle, ICombatant source, ICombatant target)
		{
			m_Owner = source;
			base.DoActionInstant(battle, source, target);
		}

		private float RecoilHealthDamage(ICombatant owner)
		{
			return owner == null ? 0f : m_RecoilHealthPercent / 100f * owner.ModifiedHealth;
		}

		protected override void AddLowerEffectValues(List<float> values)
		{
			values.Add(m_RecoilPercent);
			values.Add(RecoilHealthDamage(m_Owner));
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", ((int)EvaluateIgnoreDamage(invoker)).ToString("0"));
			dictionary.Add("{value_2}", m_RecoilPercent.ToString("0"));
			dictionary.Add("{value_3}", ((int)RecoilHealthDamage(invoker)).ToString("0"));
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}
	}
}
