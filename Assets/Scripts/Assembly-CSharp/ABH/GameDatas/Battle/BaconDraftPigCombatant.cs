using System.Collections.Generic;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;

namespace ABH.GameDatas.Battle
{
	// A pig drafted in Bacon Draft (BaconDraft.cs). On the enemy side it is an ordinary AI pig. On the player's side it
	// fights for the birds and takes its moves from the player: like a bird, GetSkill(0) is the move used on an enemy
	// and GetSkill(1) the one used on an ally (null when the pig has no support skill); it has no rage skill. A pig with
	// several attacks has the one the player picked (ChooseAttack; its first by default). Only under auto battle does
	// its own AI roll one (PrepareTurn).
	public class BaconDraftPigCombatant : PigCombatant
	{
		private readonly Faction m_Faction;

		private SkillBattleDataBase m_TurnAttack;

		// While set, GetSkill uses the pig's own skill order (for its AI's combo lookups).
		private bool m_RawIndices;

		public string CardNameId { get; private set; }

		// Summoned in battle (a Banshee's Cry for Help), not drafted: no card, not replaced, not counted for the win.
		public bool IsSummon { get; set; }

		public override Faction CombatantFaction
		{
			get
			{
				return m_Faction;
			}
			set
			{
			}
		}

		// The card's name (two guards share "Pig Guard").
		public override string CombatantName
		{
			get
			{
				return BaconDraft.PigName(CardNameId);
			}
		}

		public bool IsPlayerSide
		{
			get
			{
				return m_Faction == Faction.Birds;
			}
		}

		public BaconDraftPigCombatant(PigGameData model, Faction faction, string cardNameId)
			: base(model)
		{
			m_Faction = faction;
			CardNameId = cardNameId;
			KnockOutOnDefeat = false;
		}

		private List<SkillBattleDataBase> OwnSkills()
		{
			var list = new List<SkillBattleDataBase>();
			var count = Model.Skills != null ? Model.Skills.Count : 0;
			for (var i = 0; i < count; i++)
			{
				var skill = base.GetSkill(i);
				if (skill != null)
				{
					list.Add(skill);
				}
			}
			return list;
		}

		public SkillBattleDataBase FirstAttack
		{
			get
			{
				foreach (var skill in OwnSkills())
				{
					if (IsAttack(skill))
					{
						return skill;
					}
				}
				return null;
			}
		}

		public SkillBattleDataBase SupportSkill
		{
			get
			{
				foreach (var skill in OwnSkills())
				{
					if (skill.Model.Balancing.TargetType == SkillTargetTypes.Support)
					{
						return skill;
					}
				}
				return null;
			}
		}

		public SkillBattleDataBase AttackSkill
		{
			get
			{
				return m_TurnAttack != null && OwnSkills().Contains(m_TurnAttack) ? m_TurnAttack : FirstAttack;
			}
		}

		// Every attack the pig has, in its own skill order (the Papers targeting style lists them all).
		public List<SkillBattleDataBase> Attacks
		{
			get
			{
				var list = new List<SkillBattleDataBase>();
				foreach (var skill in OwnSkills())
				{
					if (IsAttack(skill))
					{
						list.Add(skill);
					}
				}
				return list;
			}
		}

		// The player picked which attack to use this turn (overrides the AI's roll until the next PrepareTurn).
		public void ChooseAttack(SkillBattleDataBase skill)
		{
			if (skill != null && IsAttack(skill) && OwnSkills().Contains(skill))
			{
				m_TurnAttack = skill;
			}
		}

		private static bool IsAttack(SkillBattleDataBase skill)
		{
			var type = skill.Model.Balancing.TargetType;
			return type == SkillTargetTypes.Attack || type == SkillTargetTypes.Combo;
		}

		public override SkillBattleDataBase GetSkill(int index)
		{
			if (!IsPlayerSide || m_RawIndices)
			{
				return base.GetSkill(index);
			}
			// Builds the skill list on first use.
			base.GetSkill(0);
			switch (index)
			{
			case 0:
				return AttackSkill;
			case 1:
				return SupportSkill;
			default:
				return null;
			}
		}

		// A pig never marks its own turn as done (the pigs' turn order does that). On the player's side it acts in the
		// birds' turn, which waits until every bird-side combatant has acted, so it does what a bird does.
		public override void RaiseSkillTriggered(ICombatant invoker, ICombatant target)
		{
			if (!IsPlayerSide)
			{
				base.RaiseSkillTriggered(invoker, target);
				return;
			}
			if (ExtraTurns > 0)
			{
				ExtraTurns--;
			}
			else
			{
				ActedThisTurn = true;
				RaiseTurnEnded(0);
			}
		}

		// Turn start. The player's pig is fully player-controlled: no AI pick, it starts on its first attack and the
		// player chooses (papers: ChooseAttack). The AI roll below is kept for a pig on the player's side under auto battle.
		public void PrepareTurn(BattleGameData battle, bool playerPicks = true)
		{
			if (!IsPlayerSide)
			{
				return;
			}
			if (playerPicks)
			{
				m_TurnAttack = null;
				return;
			}
			var attacks = 0;
			foreach (var skill in OwnSkills())
			{
				if (IsAttack(skill))
				{
					attacks++;
				}
			}
			if (attacks <= 1)
			{
				m_TurnAttack = null;
				return;
			}
			m_RawIndices = true;
			try
			{
				for (var tries = 0; tries < 4; tries++)
				{
					var rolled = DIContainerLogic.GetBattleService().GetNextSkill(battle, this);
					if (rolled != null && IsAttack(rolled))
					{
						m_TurnAttack = rolled;
						return;
					}
				}
				m_TurnAttack = null;
			}
			finally
			{
				m_RawIndices = false;
			}
		}
	}
}
