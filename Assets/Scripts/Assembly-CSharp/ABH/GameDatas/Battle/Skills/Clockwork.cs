using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using UnityEngine;

namespace ABH.GameDatas.Battle.Skills
{
	// "Clockwork" passive: the combatant's next move is decided ahead of time and shown over it as a cog marker (the
	// taunt crosshair's cog twin, VFX "Clockwork_Cog") holding the icon of whoever that move targets. See
	// ClockworkPlanner. AI combatants only (never a player's bird, whose moves aren't known in advance).
	public class Clockwork : SkillBattleDataBase
	{
		public override IEnumerator DoAction(BattleGameData battle, ICombatant source, ICombatant target, bool shared = false, bool illusion = false)
		{
			DoActionInstant(battle, source, target);
			yield break;
		}

		public override void DoActionInstant(BattleGameData battle, ICombatant source, ICombatant target)
		{
			// Nothing to apply: ClockworkPlanner (ticked by BattleMgr) plans and shows the moves.
			m_Source = source;
		}

		// The Clockwork passive of an AI-controlled combatant, or null.
		public static Clockwork Of(ICombatant combatant)
		{
			if (combatant == null || combatant is BirdCombatant)
			{
				return null;
			}
			var skills = combatant.GetSkills();
			if (skills == null)
			{
				return null;
			}
			for (var i = 0; i < skills.Count; i++)
			{
				var clockwork = skills[i] as Clockwork;
				if (clockwork != null)
				{
					return clockwork;
				}
			}
			return null;
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(Model.SkillDescription, new Dictionary<string, string>());
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(Model.SkillDescription, new Dictionary<string, string>());
		}
	}

	// Plans for Clockwork combatants.
	//
	// A plan is the skill the combatant will use on its next turn plus the target of each of its steps: one step for
	// most skills, one per swing for RepeatedSwingsAttack (every swing's random target is rolled in advance). Plans
	// are made with the normal AI (BattleService.GetNextSkill / GetNextTarget, same fallbacks as the turn), so making
	// one commits the combo step and the random rolls the turn would have made; the turn then runs that plan
	// (CharacterControllerBattleGround.DoTurn -> TakePlan).
	//
	// When: at battle start (first tick), right after each of the combatant's turns (OnTurnDone, from
	// BattleMgr.StartCombatantTurn, before any extra turn), and whenever the plan stops holding up (Tick, every frame):
	//  - a target that left the fight is re-picked (step 0 with the skill's own targeting, later swings at random);
	//  - a skill it can no longer use (ammo, a forced move order) means a whole new plan;
	//  - a taunt redirects an attack's first step to the taunter while it lasts (as the turn's OnTarget trigger will).
	// A charging combatant shows its charge's live target. During its own turn the plan is left alone, except that a
	// multi-swing attack moves the cog on to the next swing's target as each swing lands (SwingTarget / NextSwing).
	//
	// Random attack targets (RandomAttackTarget / RandomAttackDone): wherever a random enemy would be rolled for a
	// Clockwork combatant's attack, it attacks the cog's target instead.
	//  - Made to attack outside its own move (Assault, Order, Porky's goad, Repeat After Me): the plan is held while
	//    that attack runs, then thrown away and made again.
	//  - Inside its own turn (a skill that rolls random targets, e.g. Spray): the hit goes at the cog's target, then
	//    the next hit's target is rolled and shown before it lands.
	// When the cog shows an ally (a planned support), it has no enemy to give: the target is rolled as usual.
	public static class ClockworkPlanner
	{
		public const string IndicatorIdent = "Clockwork_Cog";

		// A plan that could not be made (or keeps going stale) is retried at most this often.
		private const float RetryInterval = 0.5f;

		private class Plan
		{
			public SkillBattleDataBase Skill;

			public readonly List<ICombatant> Steps = new List<ICombatant>();

			public int Step;

			public bool Acting;

			// Acting only because something else made it attack (RandomAttackTarget): made again once that's done.
			public bool Forced;

			public float MadeAt;

			public string Icon;
		}

		private static BattleGameData s_Battle;

		private static readonly Dictionary<ICombatant, Plan> s_Plans = new Dictionary<ICombatant, Plan>();

		private static readonly List<ICombatant> s_Gone = new List<ICombatant>();

		private static bool s_Planning;

		private static void SyncBattle(BattleGameData battle)
		{
			if (battle != s_Battle)
			{
				s_Battle = battle;
				s_Plans.Clear();
			}
		}

		// Every frame (BattleMgr.Update): keeps each Clockwork combatant's plan valid and its cog current.
		public static void Tick(BattleMgrBase mgr)
		{
			var battle = mgr != null ? mgr.Model : null;
			List<ICombatant> pigs;
			if (battle == null || battle.m_CombatantsPerFaction == null || !battle.m_CombatantsPerFaction.TryGetValue(Faction.Pigs, out pigs))
			{
				return;
			}
			SyncBattle(battle);
			var ended = mgr.IsBattleEnded();
			for (var i = 0; i < pigs.Count; i++)
			{
				var c = pigs[i];
				if (Clockwork.Of(c) == null || c.CombatantView == null || c.CombatantView.m_AssetController == null)
				{
					continue;
				}
				if (ended || !c.IsParticipating)
				{
					SetIndicator(c, null, null);
					s_Plans.Remove(c);
					continue;
				}
				Show(c, Refresh(battle, c, false));
			}
			s_Gone.Clear();
			foreach (var c in s_Plans.Keys)
			{
				if (!pigs.Contains(c))
				{
					s_Gone.Add(c);
				}
			}
			foreach (var c in s_Gone)
			{
				if (c.CombatantView != null)
				{
					SetIndicator(c, null, null);
				}
				s_Plans.Remove(c);
			}
		}

		// DoTurn start: the plan is being carried out now.
		public static void OnTurnStarted(ICombatant c)
		{
			Plan plan;
			if (s_Plans.TryGetValue(c, out plan))
			{
				plan.Acting = true;
			}
		}

		// DoTurn, when the AI picks this turn's move: the planned skill (and AttackTarget to use), or null to let the
		// AI pick as usual (not Clockwork, or nothing could be planned).
		public static SkillBattleDataBase TakePlan(BattleGameData battle, ICombatant c, out ICombatant target)
		{
			target = null;
			if (battle == null || Clockwork.Of(c) == null)
			{
				return null;
			}
			SyncBattle(battle);
			// Checked once more as the turn starts (OnTurnStarted already marked it as being carried out).
			Plan current;
			if (s_Plans.TryGetValue(c, out current))
			{
				current.Acting = false;
			}
			var plan = Refresh(battle, c, true);
			if (plan == null || plan.Skill == null)
			{
				return null;
			}
			target = Effective(c, plan, 0);
			if (target == null)
			{
				return null;
			}
			plan.Acting = true;
			plan.Step = 0;
			Show(c, plan);
			return plan.Skill;
		}

		// After the combatant's turn (BattleMgr.StartCombatantTurn): plan the next one (a started charge keeps going).
		public static void OnTurnDone(BattleGameData battle, ICombatant c)
		{
			if (battle == null || Clockwork.Of(c) == null)
			{
				return;
			}
			SyncBattle(battle);
			s_Plans.Remove(c);
			if (!c.IsParticipating || c.CombatantView == null)
			{
				return;
			}
			Show(c, Refresh(battle, c, true));
		}

		// RepeatedSwingsAttack, before swing `index` (> 0): that swing's planned target, re-rolled among `enemies`
		// if it left the fight. Null when the combatant has no plan for it (the skill then rolls its own).
		public static ICombatant SwingTarget(ICombatant c, int index, List<ICombatant> enemies)
		{
			Plan plan;
			if (!s_Plans.TryGetValue(c, out plan) || !plan.Acting || enemies == null || enemies.Count == 0)
			{
				return null;
			}
			while (plan.Steps.Count <= index)
			{
				plan.Steps.Add(null);
			}
			if (!enemies.Contains(plan.Steps[index]))
			{
				plan.Steps[index] = enemies[Random.Range(0, enemies.Count)];
			}
			plan.Step = index;
			Show(c, plan);
			return plan.Steps[index];
		}

		// RepeatedSwingsAttack, after a swing lands with more to come: the cog moves on to the next swing's target.
		public static void NextSwing(BattleGameData battle, ICombatant c, int index)
		{
			Plan plan;
			if (!s_Plans.TryGetValue(c, out plan) || !plan.Acting)
			{
				return;
			}
			while (plan.Steps.Count <= index)
			{
				plan.Steps.Add(null);
			}
			if (!IsLiveTarget(plan.Steps[index]))
			{
				plan.Steps[index] = RandomEnemy(battle, c);
			}
			plan.Step = index;
			Show(c, plan);
		}

		// A random enemy is about to be rolled for c's attack among `candidates`: the cog's target instead, or null to
		// roll as usual (not Clockwork, nothing planned, or the cog shows an ally). Pair with RandomAttackDone.
		public static ICombatant RandomAttackTarget(BattleGameData battle, ICombatant c, IList<ICombatant> candidates)
		{
			if (battle == null || candidates == null || Clockwork.Of(c) == null || !c.IsParticipating)
			{
				return null;
			}
			SyncBattle(battle);
			var plan = Refresh(battle, c, true);
			if (plan == null || plan.Skill == null)
			{
				return null;
			}
			var target = Effective(c, plan, plan.Step);
			if (!IsLiveTarget(target) || target.CombatantFaction == c.CombatantFaction || !candidates.Contains(target))
			{
				if (!plan.Acting)
				{
					return null;
				}
				// Its own turn, and this hit's target fell: roll it now (and show it).
				var live = candidates.Where(e => IsLiveTarget(e) && e.CombatantFaction != c.CombatantFaction && !e.IsBanner).ToList();
				if (live.Count == 0)
				{
					return null;
				}
				target = live[Random.Range(0, live.Count)];
			}
			// Stored, so a taunter (shown in place of the planned target) stays shown while the attack runs.
			while (plan.Steps.Count <= plan.Step)
			{
				plan.Steps.Add(null);
			}
			plan.Steps[plan.Step] = target;
			if (!plan.Acting)
			{
				// Made to attack by something else: keep this plan (and the cog) until that attack is done.
				plan.Acting = true;
				plan.Forced = true;
			}
			Show(c, plan);
			return target;
		}

		// After an attack that used RandomAttackTarget. Made to attack by something else: the next move is planned
		// again. In its own turn with more random hits to come (moreHits): the next hit's target is rolled and shown.
		public static void RandomAttackDone(BattleGameData battle, ICombatant c, bool moreHits = false)
		{
			Plan plan;
			if (battle == null || !s_Plans.TryGetValue(c, out plan))
			{
				return;
			}
			if (plan.Forced)
			{
				s_Plans.Remove(c);
				if (c.IsParticipating && c.CombatantView != null)
				{
					Show(c, Refresh(battle, c, true));
				}
				return;
			}
			if (plan.Acting && moreHits)
			{
				NextSwing(battle, c, plan.Step + 1);
			}
		}

		private static Plan Refresh(BattleGameData battle, ICombatant c, bool force)
		{
			Plan plan;
			s_Plans.TryGetValue(c, out plan);
			if (plan != null && plan.Acting)
			{
				return plan;
			}
			if (c.ChachedSkill != null)
			{
				// Charging: the charge goes off at its own (live) target; a fallen target is re-picked by the game.
				if (plan == null)
				{
					plan = new Plan();
					s_Plans[c] = plan;
				}
				plan.Skill = c.ChachedSkill;
				plan.Steps.Clear();
				plan.Steps.Add(c.AttackTarget);
				plan.Step = 0;
				return plan;
			}
			if (plan == null || !StillHolds(battle, c, plan))
			{
				if (!force && plan != null && Time.time - plan.MadeAt < RetryInterval)
				{
					return plan;
				}
				plan = MakePlan(battle, c) ?? plan;
			}
			return plan;
		}

		// False when the plan has to be made again. Re-picks targets that left the fight where it can.
		private static bool StillHolds(BattleGameData battle, ICombatant c, Plan plan)
		{
			if (plan.Skill == null || !c.GetSkills().Contains(plan.Skill) || AttackAndForceMoveOrder.ForceSkill(battle, c, plan.Skill) != plan.Skill || !Ammo.CanAfford(c, plan.Skill) || plan.Steps.Count == 0)
			{
				return false;
			}
			if (!IsLiveTarget(plan.Steps[0]))
			{
				var target = PickTarget(battle, c, plan.Skill);
				if (target == null)
				{
					return false;
				}
				plan.Steps[0] = target;
			}
			for (var i = 1; i < plan.Steps.Count; i++)
			{
				if (!IsLiveTarget(plan.Steps[i]))
				{
					plan.Steps[i] = RandomEnemy(battle, c);
				}
			}
			return true;
		}

		private static Plan MakePlan(BattleGameData battle, ICombatant c)
		{
			if (s_Planning)
			{
				return null;
			}
			s_Planning = true;
			var service = DIContainerLogic.GetBattleService();
			var savedTarget = c.AttackTarget;
			var plan = new Plan { MadeAt = Time.time };
			try
			{
				// Same picks and fallbacks as CharacterControllerBattleGround.DoTurn / SafeEvaluateTarget.
				var skill = service.GetNextSkill(battle, c);
				if (skill == null || !service.GetNextTarget(battle, c, skill.Model, c.CombatantFaction))
				{
					skill = service.GetFallbackSkill(c);
					if (skill != null && !service.GetNextTarget(battle, c, skill.Model, c.CombatantFaction))
					{
						skill = service.GetSupportSkill(c);
						if (skill != null && !service.GetNextTarget(battle, c, skill.Model, c.CombatantFaction))
						{
							service.GetRandomTarget(battle, c, skill.Model, c.CombatantFaction);
						}
					}
				}
				plan.Skill = skill;
				plan.Steps.Add(skill != null ? c.AttackTarget : null);
				var swings = skill as RepeatedSwingsAttack;
				if (swings != null)
				{
					for (var i = 1; i < swings.SwingCount; i++)
					{
						plan.Steps.Add(RandomEnemy(battle, c));
					}
				}
			}
			finally
			{
				c.AttackTarget = savedTarget;
				s_Planning = false;
			}
			s_Plans[c] = plan;
			return plan;
		}

		// A new target for the planned skill, by its own targeting (AttackTarget untouched).
		private static ICombatant PickTarget(BattleGameData battle, ICombatant c, SkillBattleDataBase skill)
		{
			var service = DIContainerLogic.GetBattleService();
			var savedTarget = c.AttackTarget;
			try
			{
				if (!service.GetNextTarget(battle, c, skill.Model, c.CombatantFaction) && !service.GetRandomTarget(battle, c, skill.Model, c.CombatantFaction))
				{
					return null;
				}
				return IsLiveTarget(c.AttackTarget) ? c.AttackTarget : null;
			}
			finally
			{
				c.AttackTarget = savedTarget;
			}
		}

		// Same pool RepeatedSwingsAttack rolls its later swings from.
		private static ICombatant RandomEnemy(BattleGameData battle, ICombatant c)
		{
			var enemies = battle.m_CombatantsByInitiative.Where(e => e.CombatantFaction != c.CombatantFaction && e.IsParticipating && !e.IsBanner).ToList();
			return enemies.Count == 0 ? null : enemies[Random.Range(0, enemies.Count)];
		}

		private static bool IsLiveTarget(ICombatant target)
		{
			return target != null && target.IsParticipating;
		}

		// The target step `index` will really hit: an attack's first step goes to a taunter while the taunt lasts.
		private static ICombatant Effective(ICombatant c, Plan plan, int index)
		{
			if (index >= plan.Steps.Count)
			{
				return null;
			}
			if (index == 0 && !plan.Acting)
			{
				var taunter = GetTaunter(c, plan.Skill);
				if (taunter != null)
				{
					return taunter;
				}
			}
			return plan.Steps[index];
		}

		// The enemy taunting c, when the skill is an attack (taunts don't redirect supports), as the OnTarget trigger.
		private static ICombatant GetTaunter(ICombatant c, SkillBattleDataBase skill)
		{
			if (skill == null || skill.Model.Balancing.TargetType != SkillTargetTypes.Attack || c.CurrrentEffects == null)
			{
				return null;
			}
			ICombatant taunter = null;
			foreach (var effect in c.CurrrentEffects.Values)
			{
				if (effect == null || effect.m_IsRemoved || effect.m_Effects == null || effect.m_Source == null || effect.m_Source.CombatantFaction == c.CombatantFaction || !effect.m_Source.IsParticipating)
				{
					continue;
				}
				if (effect.m_Effects.Any(e => e.EffectType == BattleEffectType.Taunt))
				{
					taunter = effect.m_Source;
				}
			}
			return taunter;
		}

		private static void Show(ICombatant c, Plan plan)
		{
			if (c.CombatantView == null || c.CombatantView.m_AssetController == null)
			{
				return;
			}
			var target = plan != null && plan.Skill != null ? Effective(c, plan, plan.Step) : null;
			if (target == null)
			{
				SetIndicator(c, plan, null);
				return;
			}
			// Shown even while taunted: the cog sits top right of the pig (its prefab's own mirrored Loop/Trigger clips),
			// the taunt crosshair top left, so both the taunter and the real next target (an ally for a support) show.
			string fallback;
			var icon = IconFor(plan.Skill, target, out fallback);
			SetIndicator(c, plan, icon, fallback);
		}

		// The target face sprite (GenericElements atlas) for the plan's current step, and the generic face to use when
		// the atlas has no sprite for that combatant.
		private static string IconFor(SkillBattleDataBase skill, ICombatant target, out string fallback)
		{
			fallback = target.CombatantFaction == Faction.Pigs ? "Target_Pig" : "Target_Bird";
			if (skill.Model.SkillParameters != null && skill.Model.SkillParameters.ContainsKey("all"))
			{
				return target.CombatantFaction == Faction.Pigs ? "Target_Pigs" : "Target_Birds";
			}
			return "Target_" + target.CombatantAssetId;
		}

		// For the cog on a skill card (ClockworkCardCog): true while that skill is c's planned move, with the face of
		// whoever its current step targets.
		public static bool TryGetCardIcon(ICombatant c, SkillBattleDataBase skill, out string icon, out string fallback)
		{
			icon = fallback = null;
			Plan plan;
			if (c == null || skill == null || !c.IsParticipating || !s_Plans.TryGetValue(c, out plan) || plan.Skill == null)
			{
				return false;
			}
			if (plan.Skill != skill && plan.Skill.Model.Balancing.NameId != skill.Model.Balancing.NameId)
			{
				return false;
			}
			var target = Effective(c, plan, plan.Step);
			if (target == null)
			{
				return false;
			}
			icon = IconFor(plan.Skill, target, out fallback);
			return true;
		}

		// Tap-and-hold card: adds a cog (live, see ClockworkCardCog) at the right end of the skill's name strip, sized
		// so 70% of it is on the strip and 30% hangs into the description below. The ammo tag moves left of it.
		public static void ShowOnSkillCard(UISprite plate, SkillBattleDataBase skill, ICombatant invoker)
		{
			if (plate == null)
			{
				return;
			}
			var header = plate.cachedTransform.parent;
			var old = header.Find(ClockworkCardCog.ObjectName);
			if (old != null)
			{
				old.name = ClockworkCardCog.ObjectName + "_Old";
				Object.Destroy(old.gameObject);
			}
			if (skill == null || Clockwork.Of(invoker) == null || skill.Model.Balancing.TargetType == SkillTargetTypes.Passive)
			{
				return;
			}
			ClockworkCardCog.Create(header, plate, invoker, skill);
		}

		// Spawns, updates or (icon null) removes the cog over c.
		private static void SetIndicator(ICombatant c, Plan plan, string icon, string fallback = null)
		{
			var view = c.CombatantView;
			var shown = view.CheckAndContainsVisualEffect(IndicatorIdent);
			if (icon == null)
			{
				if (shown)
				{
					var indicator = view.LastingVisualEffects[IndicatorIdent];
					Object.Destroy(indicator, indicator.PlayAnimationOrAnimatorState("End"));
					view.LastingVisualEffects.Remove(IndicatorIdent);
				}
				if (plan != null)
				{
					plan.Icon = null;
				}
				return;
			}
			if (!shown)
			{
				VisualEffectSetting setting;
				if (view.m_BattleMgr == null || !DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(IndicatorIdent, out setting))
				{
					return;
				}
				foreach (var visualEffect in setting.VisualEffects.Where(v => v.SpawnTiming == VisualEffectSpawnTiming.Affected))
				{
					view.m_BattleMgr.InstantiateEffect(c, visualEffect, setting, new List<ICombatant> { c }, false);
				}
				if (!view.CheckAndContainsVisualEffect(IndicatorIdent))
				{
					return;
				}
				plan.Icon = null;
			}
			if (plan.Icon == icon)
			{
				return;
			}
			plan.Icon = icon;
			var spriteChange = view.LastingVisualEffects[IndicatorIdent].GetComponentInChildren<BattleFXSpriteChange>();
			if (spriteChange != null && spriteChange.m_Sprite != null)
			{
				// Most pigs have no face of their own in the atlas: the generic pig (or bird) face stands in.
				var atlas = spriteChange.m_Sprite.atlas;
				if (atlas != null && atlas.GetSprite(icon) == null)
				{
					icon = fallback;
				}
				spriteChange.SetEffectParameter(icon);
			}
		}
	}
	// The cog on a Clockwork combatant's skill card (tap-and-hold overlay, SkillBlind): the battle marker's cog and
	// target face, shown while this skill is the planned move and following the plan live (a swing moving on, a
	// target falling, a new plan).
	public class ClockworkCardCog : MonoBehaviour
	{
		public const string ObjectName = "ClockworkCardCog";

		// The battle marker prefab: its material's texture is the cog, its icon sprite's atlas holds the faces.
		private const string MarkerPrefab = "Prefabs/5_Skills/7_Curses/SkillFX_Curse_ClockworkCog";

		// The cog drawn within the 64px texture spans 61px (outline and glow included).
		private const float VisibleShare = 61f / 64f;

		// Share of the cog on the strip; the rest hangs below it.
		private const float OnStrip = 0.7f;

		// Face : cog, as on the battle marker (60-unit icon on an 85-unit mesh).
		private const float FaceShare = 60f / 85.12f;

		private const float RightInset = 4f;

		private const float TagGap = 6f;

		private static Texture s_CogTexture;

		private static UIAtlas s_FaceAtlas;

		private ICombatant m_Combatant;

		private SkillBattleDataBase m_Skill;

		private UITexture m_Cog;

		private UISprite m_Face;

		private string m_Icon;

		public static void Create(Transform header, UISprite plate, ICombatant combatant, SkillBattleDataBase skill)
		{
			if (!LoadMarkerAssets())
			{
				return;
			}
			var go = new GameObject(ObjectName);
			go.layer = header.gameObject.layer;
			go.transform.parent = header;
			go.transform.localRotation = Quaternion.identity;
			go.transform.localScale = Vector3.one;
			// Texture box whose drawn cog is tall enough that 70% of it covers the strip (40px strip: 60px box).
			var box = Mathf.Round(plate.height / (OnStrip * VisibleShare));
			var visibleHalf = box * VisibleShare * 0.5f;
			var platePos = plate.cachedTransform.localPosition;
			var pivot = plate.pivotOffset;
			var top = platePos.y + (1f - pivot.y) * plate.height;
			var right = platePos.x + (1f - pivot.x) * plate.width;
			// The cog's drawn top on the strip's top edge: 70% of it on the strip, 30% below.
			go.transform.localPosition = new Vector3(right - RightInset - visibleHalf, top - visibleHalf, -6f);

			var cogGo = new GameObject("Cog");
			cogGo.layer = go.layer;
			cogGo.transform.parent = go.transform;
			cogGo.transform.localPosition = Vector3.zero;
			cogGo.transform.localRotation = Quaternion.identity;
			// Mirrored like the battle marker (its mesh plays at x scale -1), so the light half matches.
			cogGo.transform.localScale = new Vector3(-1f, 1f, 1f);
			var cog = cogGo.AddComponent<UITexture>();
			cog.mainTexture = s_CogTexture;
			cog.width = (int)box;
			cog.height = (int)box;
			cog.depth = 20;

			var faceGo = new GameObject("Face");
			faceGo.layer = go.layer;
			faceGo.transform.parent = go.transform;
			faceGo.transform.localPosition = new Vector3(0f, 0f, -1f);
			faceGo.transform.localRotation = Quaternion.identity;
			faceGo.transform.localScale = Vector3.one;
			var face = faceGo.AddComponent<UISprite>();
			face.atlas = s_FaceAtlas;
			face.width = Mathf.RoundToInt(box * FaceShare);
			face.height = face.width;
			face.depth = 21;

			var card = go.AddComponent<ClockworkCardCog>();
			card.m_Combatant = combatant;
			card.m_Skill = skill;
			card.m_Cog = cog;
			card.m_Face = face;
			card.Refresh();

			// The ammo tag (right-aligned 10px in from the strip's end, see AmmoUI) moves to TagGap left of the cog.
			var tag = header.Find(AmmoUI.SkillTagName);
			if (tag != null)
			{
				var tagRight = right - RightInset - visibleHalf * 2f - TagGap;
				tag.localPosition = new Vector3(tagRight, tag.localPosition.y, tag.localPosition.z);
			}
		}

		private static bool LoadMarkerAssets()
		{
			if (s_CogTexture != null && s_FaceAtlas != null)
			{
				return true;
			}
			var prefab = Resources.Load<GameObject>(MarkerPrefab);
			if (prefab == null)
			{
				return false;
			}
			var renderer = prefab.GetComponentInChildren<MeshRenderer>(true);
			s_CogTexture = renderer != null && renderer.sharedMaterial != null ? renderer.sharedMaterial.mainTexture : null;
			var sprite = prefab.GetComponentInChildren<UISprite>(true);
			s_FaceAtlas = sprite != null ? sprite.atlas : null;
			return s_CogTexture != null && s_FaceAtlas != null;
		}

		private void Update()
		{
			Refresh();
		}

		private void Refresh()
		{
			string icon;
			string fallback;
			var show = ClockworkPlanner.TryGetCardIcon(m_Combatant, m_Skill, out icon, out fallback);
			if (m_Cog.enabled != show)
			{
				m_Cog.enabled = show;
				m_Face.enabled = show;
			}
			if (!show || icon == m_Icon)
			{
				return;
			}
			m_Icon = icon;
			m_Face.spriteName = m_Face.atlas != null && m_Face.atlas.GetSprite(icon) == null ? fallback : icon;
		}
	}
}
