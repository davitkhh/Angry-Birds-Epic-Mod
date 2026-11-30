using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using UnityEngine;

namespace ABH.GameDatas.Battle.Skills
{
	// "Do as I Say": the caster picks an ally and decides that ally's next move: which skill it uses and on whom.
	// Nothing on screen shows the order (no crosshair or marker); the ally simply carries it out on its next real turn
	// (a stunned turn doesn't count). Ally and move are decided when the skill fires:
	//   - an Intellegent caster gives the order to the ally where it does the most good, with the move IntellegentPlanner
	//     finds best for the side the caster plays for (victory_side); its own planner scores this skill by that move;
	//   - any other caster picks a random ally and locks in the move that ally's own AI rolls at that moment
	//     (BattleService.GetNextSkill/GetNextTarget).
	// Stale orders: the moment an order can't be carried out as given any more (target fallen, skill out of ammo or
	// blocked by King DJ's forced order, skill gone), the caster reacts. Tick (BattleMgr.Update) watches every order each
	// frame; orders going stale within GatherTime of each other form one batch. Once no caster of the batch is in the
	// middle of its own turn, every one of them plays its Surprised clip at once (a caster with several stale orders is
	// surprised once), the stale orders are dropped, and then the casters cast again one after another (support clip,
	// new order): an Intellegent caster orders whichever ally is best now (the one whose order went stale included),
	// any other caster re-orders that same ally. No combatant starts its turn while a batch plays (BeforeTurn).
	// Each stale order gets one reaction: a caster that can't give a new one (knocked out, gone) leaves TakeOrder's quiet
	// fallbacks at the ally's turn: a new target, else the planner's / the ally's own new move.
	// Eligible allies: alive, participating AI combatants on the caster's side that aren't the caster, a banner, stunned,
	// charging or Clockwork (its cog would show a stale plan). Only an Intellegent caster may give a new order to an ally
	// that already has one (it replaces the old one, whoever gave it). With none, the AI never picks
	// this skill (hooks in BattleService.GetCurrentSkillFromComboAndUpdateCombo / GetNextTarget).
	// Hooks: BattleMgr.Update (Tick), CharacterControllerBattleGround.DoTurn (BeforeTurn, TakeOrder), DoTurnAfterInput
	// (no PvP AI override while obeying).
	public class DictateAllyMove : SkillBattleDataBase
	{
		private class Order
		{
			public SkillBattleDataBase Skill;

			public ICombatant Target;

			public ICombatant Caster;

			// The caster's skill that gave the order (cast again when the order goes stale).
			public DictateAllyMove Source;

			// Set when an Intellegent caster gave the order: re-picks use the planner for this side.
			public bool Smart;

			public Faction Side;

			// Its caster already reacted to it going stale (or couldn't): no further reaction.
			public bool Reacted;
		}

		private static BattleGameData s_Battle;

		private static readonly Dictionary<ICombatant, Order> s_Orders = new Dictionary<ICombatant, Order>();

		// Combatants whose current turn is an order being carried out.
		private static readonly HashSet<ICombatant> s_Obeying = new HashSet<ICombatant>();

		// Ordered allies whose stale order is queued for (or getting) its caster's reaction, in order.
		private static readonly List<ICombatant> s_ReactQueue = new List<ICombatant>();

		private static readonly HashSet<ICombatant> s_Reacting = new HashSet<ICombatant>();

		// A batch is being gathered or waits for its casters' turns to end.
		private static bool s_ReactRunning;

		// A batch is playing (surprised clips, recasts): turns wait for it.
		private static bool s_ReactPlaying;

		// Orders that go stale this close together react as one batch.
		private const float GatherTime = 0.15f;

		private static void SyncBattle(BattleGameData battle)
		{
			if (battle != s_Battle)
			{
				s_Battle = battle;
				s_Orders.Clear();
				s_Obeying.Clear();
				s_ReactQueue.Clear();
				s_Reacting.Clear();
				s_ReactRunning = false;
				s_ReactPlaying = false;
			}
		}

		public static bool IsDictateSkill(SkillGameData skill)
		{
			return skill != null && skill.Balancing.SkillTemplateType == typeof(DictateAllyMove).Name;
		}

		// Every ally that can be given an order.
		public static List<ICombatant> ValidAllies(BattleGameData battle, ICombatant source)
		{
			if (battle == null || source == null)
			{
				return new List<ICombatant>();
			}
			SyncBattle(battle);
			return battle.m_CombatantsByInitiative.Where(c => IsValidAlly(source, c)).ToList();
		}

		// A random ally that can be given an order, or null.
		public static ICombatant PickAlly(BattleGameData battle, ICombatant source)
		{
			var allies = ValidAllies(battle, source);
			return allies.Count == 0 ? null : allies[Random.Range(0, allies.Count)];
		}

		public static bool IsValidAlly(ICombatant source, ICombatant ally)
		{
			if (ally == null || ally == source || source == null || ally.CombatantFaction != source.CombatantFaction || !ally.IsParticipating || !ally.IsAlive || ally.CombatantView == null)
			{
				return false;
			}
			if (ally is BirdCombatant || ally.IsBanner || ally.IsStunned || ally.ChachedSkill != null || Clockwork.Of(ally) != null)
			{
				return false;
			}
			// Only an Intellegent caster overrides an order the ally already has.
			if (s_Orders.ContainsKey(ally) && Intellegent.Of(source) == null)
			{
				return false;
			}
			return GetOrderableSkills(ally).Count > 0;
		}

		// The ally's skills an order may name: attacks and supports, never another order.
		private static List<SkillBattleDataBase> GetOrderableSkills(ICombatant ally)
		{
			var skills = ally.GetSkills();
			if (skills == null)
			{
				return new List<SkillBattleDataBase>();
			}
			return skills.Where(s => s != null && s.Model != null && !(s is DictateAllyMove) && (s.Model.Balancing.TargetType == SkillTargetTypes.Attack || s.Model.Balancing.TargetType == SkillTargetTypes.Support)).ToList();
		}

		// The order the combatant is waiting to carry out (IntellegentPlanner plays it out instead of the ally's own
		// turn, so replacing it only scores the difference).
		public static bool TryGetOrder(ICombatant combatant, out SkillBattleDataBase skill, out ICombatant target)
		{
			skill = null;
			target = null;
			Order order;
			if (combatant == null || !s_Orders.TryGetValue(combatant, out order))
			{
				return false;
			}
			skill = order.Skill;
			target = order.Target;
			return skill != null && target != null;
		}

		public static bool HasOrder(ICombatant combatant)
		{
			return combatant != null && s_Orders.ContainsKey(combatant);
		}

		// True while the combatant's current turn is an order (CharacterControllerBattleGround skips the PvP AI then).
		public static bool IsObeying(ICombatant combatant)
		{
			return combatant != null && s_Obeying.Contains(combatant);
		}

		// The ally this caster gives the order to now: the target picked at the start of the turn while it still
		// qualifies (null: none picked), else the planner's best ally (Intellegent caster) or a random one.
		private ICombatant ChooseAlly(BattleGameData battle, ICombatant source, ICombatant target)
		{
			if (IsValidAlly(source, target))
			{
				return target;
			}
			// A player-controlled caster's pick stands.
			if (BaconDraft.UsesPickedTarget(source))
			{
				return null;
			}
			var intellegent = Intellegent.Of(source);
			if (intellegent != null)
			{
				var best = IntellegentPlanner.BestTargetFor(battle, source, this, intellegent.PlaysFor(source));
				if (IsValidAlly(source, best))
				{
					return best;
				}
			}
			return PickAlly(battle, source);
		}

		public override IEnumerator DoAction(BattleGameData battle, ICombatant source, ICombatant target, bool shared = false, bool illusion = false)
		{
			m_Source = source;
			m_Battle = battle;
			m_InitialTarget = target;
			SyncBattle(battle);
			var ally = ChooseAlly(battle, source, target);
			if (ally == null)
			{
				yield break;
			}
			DebugLog.Log("Trigger support skill: " + base.Model.Balancing.NameId + "; Target: " + ally.CombatantName);
			yield return PlayCast(source);
			if (!IsValidAlly(source, ally))
			{
				yield break;
			}
			Dictate(battle, source, ally, this);
		}

		// Only the caster's own support clip (and the skill's Start visuals, if it has any): the order itself stays hidden.
		private IEnumerator PlayCast(ICombatant source)
		{
			m_Source = source;
			m_Targets = new List<ICombatant> { source };
			SpawnVisualEffects(VisualEffectSpawnTiming.Start, m_VisualEffectSetting);
			if (source.CombatantView != null)
			{
				yield return new WaitForSeconds(source.CombatantView.PlaySupportAnimation());
			}
		}

		public override void DoActionInstant(BattleGameData battle, ICombatant source, ICombatant target)
		{
			m_Source = source;
			SyncBattle(battle);
			var ally = ChooseAlly(battle, source, target);
			if (ally != null)
			{
				Dictate(battle, source, ally, this);
			}
		}

		// Decides and stores the ally's next move.
		public static bool Dictate(BattleGameData battle, ICombatant caster, ICombatant ally, DictateAllyMove source = null)
		{
			SyncBattle(battle);
			var order = new Order { Caster = caster, Source = source };
			var intellegent = Intellegent.Of(caster);
			if (intellegent != null)
			{
				order.Smart = true;
				order.Side = intellegent.PlaysFor(caster);
				IntellegentPlanner.BestMoveFor(battle, ally, order.Side, out order.Skill, out order.Target);
			}
			if (order.Skill == null || order.Target == null)
			{
				order.Skill = RollOwnMove(battle, ally, out order.Target);
			}
			if (order.Skill == null || order.Target == null)
			{
				DebugLog.Log("[Dictate] " + caster.CombatantNameId + " found no move to give " + ally.CombatantNameId);
				return false;
			}
			s_Orders[ally] = order;
			DebugLog.Log("[Dictate] " + caster.CombatantNameId + " orders " + ally.CombatantNameId + ": " + order.Skill.Model.Balancing.NameId + " -> " + order.Target.CombatantNameId + (order.Smart ? " (planned for " + order.Side + ")" : " (own AI roll)"));
			return true;
		}

		// The ally's own AI pick, with the fallbacks of CharacterControllerBattleGround.SafeEvaluateTarget.
		// AttackTarget is left as it was.
		private static SkillBattleDataBase RollOwnMove(BattleGameData battle, ICombatant ally, out ICombatant target)
		{
			target = null;
			var service = DIContainerLogic.GetBattleService();
			var savedTarget = ally.AttackTarget;
			try
			{
				var skill = service.GetNextSkill(battle, ally);
				if (skill is DictateAllyMove)
				{
					skill = service.GetFallbackSkill(ally);
				}
				if (skill == null || !service.GetNextTarget(battle, ally, skill.Model, ally.CombatantFaction))
				{
					skill = service.GetFallbackSkill(ally);
					if (skill != null && !service.GetNextTarget(battle, ally, skill.Model, ally.CombatantFaction))
					{
						skill = service.GetSupportSkill(ally);
						if (skill != null && !service.GetNextTarget(battle, ally, skill.Model, ally.CombatantFaction) && !service.GetRandomTarget(battle, ally, skill.Model, ally.CombatantFaction))
						{
							skill = null;
						}
					}
				}
				if (skill == null || skill is DictateAllyMove || !IsLiveTarget(ally.AttackTarget))
				{
					return null;
				}
				target = ally.AttackTarget;
				return skill;
			}
			finally
			{
				ally.AttackTarget = savedTarget;
			}
		}

		private static bool IsLiveTarget(ICombatant target)
		{
			return target != null && target.IsParticipating && target.CurrentHealth > 0f;
		}

		// The skill still names a target of the right side (attack: an enemy, support: an ally or itself).
		private static bool IsLegalTarget(ICombatant ally, SkillBattleDataBase skill, ICombatant target)
		{
			if (!IsLiveTarget(target))
			{
				return false;
			}
			var balancing = skill.Model.Balancing;
			if (balancing.TargetingBehavior == PigTargetingBehavior.Self)
			{
				return target == ally;
			}
			if (balancing.TargetType == SkillTargetTypes.Attack)
			{
				return target.CombatantFaction != ally.CombatantFaction || (balancing.TargetSelfPossible && target == ally);
			}
			return target.CombatantFaction == ally.CombatantFaction && (balancing.TargetSelfPossible || target != ally || skill.Model.SkillParameters.ContainsKey("self"));
		}

		private static bool CanCarryOut(BattleGameData battle, ICombatant c, SkillBattleDataBase skill)
		{
			return skill != null && c.GetSkills().Contains(skill) && Ammo.CanAfford(c, skill) && AttackAndForceMoveOrder.ForceSkill(battle, c, skill) == skill;
		}

		private static bool IsStale(BattleGameData battle, ICombatant c, Order order)
		{
			return !CanCarryOut(battle, c, order.Skill) || !IsLegalTarget(c, order.Skill, order.Target);
		}

		private static bool CasterCanReact(ICombatant caster, ICombatant ally)
		{
			return caster != null && caster.IsParticipating && caster.IsAlive && caster.CombatantView != null && caster.CombatantFaction == ally.CombatantFaction;
		}

		// Every frame (BattleMgr.Update): queues the caster's reaction to each order that just went stale.
		public static void Tick(BattleMgrBase mgr)
		{
			var battle = mgr != null ? mgr.Model : null;
			if (battle == null)
			{
				return;
			}
			SyncBattle(battle);
			if (s_Orders.Count == 0 || mgr.IsBattleEnded())
			{
				return;
			}
			foreach (var pair in s_Orders.ToList())
			{
				var ally = pair.Key;
				var order = pair.Value;
				if (!ally.IsParticipating || !ally.IsAlive)
				{
					s_Orders.Remove(ally);
					continue;
				}
				if (order.Reacted || s_Reacting.Contains(ally) || !IsStale(battle, ally, order))
				{
					continue;
				}
				if (!CasterCanReact(order.Caster, ally))
				{
					order.Reacted = true;
					continue;
				}
				s_Reacting.Add(ally);
				s_ReactQueue.Add(ally);
			}
			if (s_ReactQueue.Count > 0 && !s_ReactRunning)
			{
				mgr.StartCoroutine(ProcessReactions(mgr, battle));
			}
		}

		private class Reaction
		{
			public ICombatant Ally;

			public Order Order;
		}

		private static IEnumerator ProcessReactions(BattleMgrBase mgr, BattleGameData battle)
		{
			s_ReactRunning = true;
			try
			{
				while (s_ReactQueue.Count > 0 && s_Battle == battle && !mgr.IsBattleEnded())
				{
					yield return new WaitForSeconds(GatherTime);
					var batch = new List<Reaction>();
					foreach (var ally in s_ReactQueue)
					{
						Order order;
						if (s_Orders.TryGetValue(ally, out order))
						{
							batch.Add(new Reaction { Ally = ally, Order = order });
						}
					}
					// A caster in the middle of its own turn (its own hit may have felled a target) reacts once it's done;
					// the whole batch waits so the casters are surprised together. Orders going stale meanwhile join in.
					while (!mgr.IsBattleEnded() && batch.Any(r => CasterCanReact(r.Order.Caster, r.Ally) && r.Order.Caster.StartedHisTurn))
					{
						yield return null;
						foreach (var ally in s_ReactQueue)
						{
							Order order;
							if (!batch.Any(r => r.Ally == ally) && s_Orders.TryGetValue(ally, out order))
							{
								batch.Add(new Reaction { Ally = ally, Order = order });
							}
						}
					}
					var handled = batch.Select(r => r.Ally).ToList();
					s_ReactPlaying = true;
					try
					{
						yield return mgr.StartCoroutine(PlayBatch(mgr, battle, batch));
					}
					finally
					{
						if (s_Battle == battle)
						{
							s_ReactPlaying = false;
						}
					}
					foreach (var ally in handled)
					{
						s_ReactQueue.Remove(ally);
						s_Reacting.Remove(ally);
					}
					// Anything still queued whose order is gone (carried out, replaced) has nothing left to react to.
					foreach (var ally in s_ReactQueue.Where(a => !s_Orders.ContainsKey(a)).ToList())
					{
						s_ReactQueue.Remove(ally);
						s_Reacting.Remove(ally);
					}
				}
			}
			finally
			{
				if (s_Battle == battle)
				{
					s_ReactRunning = false;
				}
			}
		}

		// Every caster of the batch is surprised at once, then each one casts again in turn.
		private static IEnumerator PlayBatch(BattleMgrBase mgr, BattleGameData battle, List<Reaction> batch)
		{
			var live = new List<Reaction>();
			foreach (var r in batch)
			{
				Order current;
				if (mgr.IsBattleEnded() || !s_Orders.TryGetValue(r.Ally, out current) || current != r.Order || !IsStale(battle, r.Ally, r.Order))
				{
					continue;
				}
				r.Order.Reacted = true;
				if (CasterCanReact(r.Order.Caster, r.Ally))
				{
					live.Add(r);
				}
			}
			if (live.Count == 0)
			{
				yield break;
			}
			var surprise = 0f;
			foreach (var caster in live.Select(r => r.Order.Caster).Distinct().ToList())
			{
				DebugLog.Log("[Dictate] " + caster.CombatantNameId + " is surprised: an order it gave went stale");
				surprise = Mathf.Max(surprise, caster.CombatantView.PlaySurprisedAnimation());
			}
			yield return new WaitForSeconds(surprise);
			// The stale orders go; their allies can be ordered again.
			foreach (var r in live)
			{
				Order current;
				if (s_Orders.TryGetValue(r.Ally, out current) && current == r.Order)
				{
					s_Orders.Remove(r.Ally);
				}
			}
			foreach (var r in live)
			{
				if (mgr.IsBattleEnded())
				{
					yield break;
				}
				var caster = r.Order.Caster;
				var source = r.Order.Source ?? caster.GetSkills().OfType<DictateAllyMove>().FirstOrDefault();
				if (!CasterCanReact(caster, r.Ally))
				{
					continue;
				}
				// An Intellegent caster orders whichever ally is best now; any other caster re-orders the same ally.
				var ally = source != null && Intellegent.Of(caster) != null ? source.ChooseAlly(battle, caster, null) : (IsValidAlly(caster, r.Ally) ? r.Ally : null);
				if (ally == null)
				{
					continue;
				}
				if (source != null && !caster.IsStunned)
				{
					yield return mgr.StartCoroutine(source.PlayCast(caster));
				}
				if (!IsValidAlly(caster, ally))
				{
					// The chosen ally stopped qualifying during the clip: an Intellegent caster picks again.
					ally = source != null && Intellegent.Of(caster) != null ? source.ChooseAlly(battle, caster, null) : null;
					if (ally == null)
					{
						continue;
					}
				}
				if (Dictate(battle, caster, ally, source))
				{
					Order fresh;
					if (s_Orders.TryGetValue(ally, out fresh) && IsStale(battle, ally, fresh))
					{
						// Never react to an order that is stale from the start (that would loop).
						fresh.Reacted = true;
					}
				}
			}
		}

		// CharacterControllerBattleGround.DoTurn, before TakeOrder: no turn starts while a batch of reactions plays
		// (its orders can go to any ally).
		public static bool IsReactionPlaying(BattleGameData battle)
		{
			return battle != null && s_Battle == battle && s_ReactPlaying;
		}

		public static IEnumerator BeforeTurn(BattleGameData battle, ICombatant c)
		{
			while (IsReactionPlaying(battle))
			{
				yield return null;
			}
		}

		// CharacterControllerBattleGround.DoTurn, when the AI picks the turn's move: the ordered skill (and the
		// AttackTarget to use), or null when the combatant has no order (the AI then picks as usual). The order is used up.
		public static SkillBattleDataBase TakeOrder(BattleGameData battle, ICombatant c, out ICombatant target)
		{
			target = null;
			if (battle == null || c == null)
			{
				return null;
			}
			SyncBattle(battle);
			s_Obeying.Remove(c);
			Order order;
			if (!s_Orders.TryGetValue(c, out order))
			{
				return null;
			}
			s_Orders.Remove(c);
			var skill = order.Skill;
			if (!CanCarryOut(battle, c, skill))
			{
				// Can't be carried out any more: the planner's new best move for an Intellegent caster, else the normal AI.
				skill = null;
				if (order.Smart && IntellegentPlanner.BestMoveFor(battle, c, order.Side, out skill, out target) && skill != null && target != null)
				{
					s_Obeying.Add(c);
					DebugLog.Log("[Dictate] " + c.CombatantNameId + " can't follow its order; new planned move " + skill.Model.Balancing.NameId + " -> " + target.CombatantNameId);
					return skill;
				}
				return null;
			}
			target = order.Target;
			if (!IsLegalTarget(c, skill, target))
			{
				target = order.Smart ? IntellegentPlanner.BestTargetFor(battle, c, skill, order.Side) : null;
				if (target == null)
				{
					var service = DIContainerLogic.GetBattleService();
					var savedTarget = c.AttackTarget;
					try
					{
						if (service.GetNextTarget(battle, c, skill.Model, c.CombatantFaction) || service.GetRandomTarget(battle, c, skill.Model, c.CombatantFaction))
						{
							target = c.AttackTarget;
						}
					}
					finally
					{
						c.AttackTarget = savedTarget;
					}
				}
				if (!IsLiveTarget(target))
				{
					return null;
				}
			}
			s_Obeying.Add(c);
			DebugLog.Log("[Dictate] " + c.CombatantNameId + " follows its order: " + skill.Model.Balancing.NameId + " -> " + target.CombatantNameId);
			return skill;
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, new Dictionary<string, string>());
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
