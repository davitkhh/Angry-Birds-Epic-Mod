using System;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Battle;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using UnityEngine;

// Shows what a hovered move would do on the health bars (HealthBarPreview), fed by the bird drag
// (CharacterControllerBattleGround.SetDragHUD) and the rage drag (RageMeterController.OnDrag).
public static class HealthPreviewDirector
{
	private static readonly List<HealthBarPreview> s_Shown = new List<HealthBarPreview>();

	private static ICombatant s_Source;

	private static ICombatant s_Target;

	private static SkillBattleDataBase s_Skill;

	private static bool s_IsRage;

	// ShowHeal: a plain heal (no skill), e.g. the Infinite Hot Dog
	private static bool s_IsHeal;

	private static float s_HealAmount;

	private static RageMeterPreview s_Rage;

	private static BattleGameData s_Battle;

	// Health of everyone the forecast covers when it was shown, and the birds' rage
	private static readonly Dictionary<ICombatant, float> s_Health = new Dictionary<ICombatant, float>();

	private static float s_BirdRage;

	private static int s_WatchedFrame = -1;

	// A released move whose overlays wait for its impact (see Commit / Watch)
	private const float CommittedTimeout = 1.5f;

	private const float CommittedAttackTimeout = 6f;

	private static readonly List<HealthBarPreview> s_Committed = new List<HealthBarPreview>();

	private static RageMeterPreview s_CommittedRage;

	private static BattleGameData s_CommittedBattle;

	private static ICombatant s_CommittedSource;

	private static readonly Dictionary<ICombatant, float> s_CommittedHealth = new Dictionary<ICombatant, float>();

	private static float s_CommittedBirdRage;

	private static float s_CommittedAt;

	private static bool s_SawAttacking;

	// Papers targeting (PaperTargeting) previews on hover, with no button held: it marks each frame it hovers, so the
	// overlays don't take the missing press for a drag that ended unseen.
	private static int s_HoverFrame = -1;

	public static void MarkHoverHeld()
	{
		s_HoverFrame = Time.frameCount;
	}

	public static bool HoverHeld
	{
		get
		{
			return Time.frameCount - s_HoverFrame <= 1;
		}
	}

	public static void Show(BattleGameData battle, ICombatant source, SkillBattleDataBase skill, ICombatant target, bool isRage)
	{
		if (IsActing(battle, source))
		{
			Clear();
			return;
		}
		if (s_Shown.Count > 0 && source == s_Source && target == s_Target && skill == s_Skill && isRage == s_IsRage)
		{
			return;
		}
		Clear();
		s_Source = source;
		s_Target = target;
		s_Skill = skill;
		s_IsRage = isRage;
		HealthPreviewContext ctx;
		try
		{
			ctx = HealthPreviewCalculator.PredictAll(battle, source, skill, target, isRage);
		}
		catch (Exception e)
		{
			Debug.LogWarning("[HealthPreview] " + (skill != null ? skill.GetType().Name : "?") + ": " + e);
			return;
		}
		// the rage chili (RageMeterPreview)
		Display(battle, ctx, RageMeterPreview.Show(battle, source, ctx.Rage, isRage));
	}

	// A heal of amount (before the target's healing modifiers) that comes from no skill: the Infinite Hot Dog
	// (HotDogMeters) dragged over a bird.
	public static void ShowHeal(BattleGameData battle, ICombatant target, float amount)
	{
		if (IsActing(battle, null))
		{
			Clear();
			return;
		}
		if (s_Shown.Count > 0 && s_IsHeal && target == s_Target && Mathf.Abs(amount - s_HealAmount) < 0.01f)
		{
			return;
		}
		Clear();
		s_IsHeal = true;
		s_Target = target;
		s_HealAmount = amount;
		var ctx = new HealthPreviewContext
		{
			Battle = battle,
			Source = target,
			Target = target
		};
		if (battle != null && target != null)
		{
			ctx.AddHeal(target, amount);
		}
		foreach (var key in ctx.Forecasts.Where(p => p.Value.IsEmpty || p.Key.CombatantView == null).Select(p => p.Key).ToList())
		{
			ctx.Forecasts.Remove(key);
		}
		Display(battle, ctx, null);
	}

	private static void Display(BattleGameData battle, HealthPreviewContext ctx, RageMeterPreview rage)
	{
		var target = ctx.Target;
		s_Battle = battle;
		s_BirdRage = battle != null ? battle.GetFactionRage(Faction.Birds) : 0f;
		if (target != null)
		{
			s_Health[target] = target.CurrentHealth;
		}
		s_Rage = rage;
		foreach (var pair in ctx.Forecasts)
		{
			if (pair.Key != null)
			{
				s_Health[pair.Key] = pair.Key.CurrentHealth;
			}
			var view = pair.Key.CombatantView;
			if (view == null)
			{
				continue;
			}
			var bar = view.GetComponentInChildren<CharacterHealthBar>();
			if (bar == null || bar is CharacterChunkHealthBar || !bar.gameObject.activeInHierarchy)
			{
				continue;
			}
			var preview = bar.GetComponent<HealthBarPreview>();
			if (preview == null)
			{
				preview = bar.gameObject.AddComponent<HealthBarPreview>();
			}
			if (preview.Show(pair.Value))
			{
				s_Shown.Add(preview);
			}
		}
		if (s_Shown.Count == 0)
		{
			// remembered anyway, so an empty hover isn't predicted again every frame
			s_Shown.Add(null);
		}
	}

	public static void Clear()
	{
		foreach (var preview in s_Shown)
		{
			if (preview != null)
			{
				preview.Hide();
			}
		}
		if (s_Rage != null)
		{
			s_Rage.Hide();
		}
		Reset();
	}

	// The move was released on the hovered target: the overlays stay up until its first hit or heal lands
	public static void Commit()
	{
		LandCommitted();
		foreach (var preview in s_Shown)
		{
			if (preview != null)
			{
				preview.Commit();
				s_Committed.Add(preview);
			}
		}
		if (s_Rage != null)
		{
			s_Rage.Commit();
			s_CommittedRage = s_Rage;
		}
		if (s_Committed.Count > 0 || s_CommittedRage != null)
		{
			s_CommittedBattle = s_Battle;
			s_CommittedSource = s_Source;
			s_CommittedBirdRage = s_BirdRage;
			s_CommittedAt = Time.realtimeSinceStartup;
			s_SawAttacking = false;
			foreach (var pair in s_Health)
			{
				s_CommittedHealth[pair.Key] = pair.Value;
			}
		}
		Reset();
	}

	// The committed move made its impact (or never will): the overlays go, a changed maximum health keeps its hold
	private static void LandCommitted()
	{
		foreach (var preview in s_Committed)
		{
			if (preview != null)
			{
				preview.Land();
			}
		}
		if (s_CommittedRage != null)
		{
			s_CommittedRage.Hide();
		}
		s_Committed.Clear();
		s_CommittedRage = null;
		s_CommittedBattle = null;
		s_CommittedSource = null;
		s_CommittedHealth.Clear();
	}

	// Called every frame by the shown overlays (HealthBarPreview / RageMeterPreview LateUpdate).
	// Hover: once anyone the forecast covers gets hit or healed, an attack is under way, or the birds' rage moved,
	// the prediction is stale and every overlay goes.
	// Released move: the overlays go on its impact - the first health or rage change - or when the attack ends
	// without one (a miss), with a timeout for moves that change nothing right away.
	public static void Watch()
	{
		if (s_WatchedFrame == Time.frameCount)
		{
			return;
		}
		s_WatchedFrame = Time.frameCount;
		if (s_Committed.Count > 0 || s_CommittedRage != null)
		{
			var attacking = s_CommittedSource != null && s_CommittedSource.IsAttacking;
			s_SawAttacking |= attacking;
			var waited = Time.realtimeSinceStartup - s_CommittedAt;
			if (Changed(s_CommittedBattle, s_CommittedHealth, s_CommittedBirdRage) || (s_SawAttacking && !attacking) || waited > (s_SawAttacking ? CommittedAttackTimeout : CommittedTimeout))
			{
				LandCommitted();
			}
		}
		if (s_Shown.Count == 0 && s_Rage == null)
		{
			return;
		}
		if (IsActing(s_Battle, s_Source) || Changed(s_Battle, s_Health, s_BirdRage))
		{
			Clear();
		}
	}

	private static bool Changed(BattleGameData battle, Dictionary<ICombatant, float> health, float birdRage)
	{
		if (battle != null && Mathf.Abs(battle.GetFactionRage(Faction.Birds) - birdRage) > 0.01f)
		{
			return true;
		}
		foreach (var pair in health)
		{
			if (Mathf.Abs(pair.Key.CurrentHealth - pair.Value) > 0.01f)
			{
				return true;
			}
		}
		return false;
	}

	private static bool IsActing(BattleGameData battle, ICombatant source)
	{
		if (source != null && source.IsAttacking)
		{
			return true;
		}
		if (battle != null && battle.m_CombatantsByInitiative != null)
		{
			foreach (var combatant in battle.m_CombatantsByInitiative)
			{
				if (combatant != null && combatant.IsAttacking)
				{
					return true;
				}
			}
		}
		return false;
	}

	private static void Reset()
	{
		s_Battle = null;
		s_Health.Clear();
		s_BirdRage = 0f;
		s_Shown.Clear();
		s_Source = null;
		s_Target = null;
		s_Skill = null;
		s_IsRage = false;
		s_IsHeal = false;
		s_HealAmount = 0f;
		s_Rage = null;
	}
}
