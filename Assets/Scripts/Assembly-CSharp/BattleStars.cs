using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas;
using ABH.GameDatas.Battle;
using ABH.GameDatas.Interfaces;
using ABH.Shared.BalancingData;
using ABH.Shared.Generic;
using UnityEngine;

// Battle stars whose score requirement can be swapped for a condition, per star position
// (BattleBalancingData.Stars, 0 = first star). A Regular star keeps the usual score threshold of its position:
// star N needs N * score-per-star, whatever the other stars are.
public static class BattleStars
{
	public const int Count = 3;

	private static readonly Dictionary<string, Texture2D> s_Icons = new Dictionary<string, Texture2D>();

	public static StarCondition Get(BattleBalancingData balancing, int index)
	{
		if (balancing == null || balancing.Stars == null || index < 0 || index >= balancing.Stars.Count)
		{
			return null;
		}
		var star = balancing.Stars[index];
		return star != null && star.Type != StarConditionType.Regular ? star : null;
	}

	public static bool IsRegular(BattleBalancingData balancing, int index)
	{
		return Get(balancing, index) == null;
	}

	public static bool HasConditions(BattleBalancingData balancing)
	{
		for (var i = 0; i < Count; i++)
		{
			if (Get(balancing, i) != null)
			{
				return true;
			}
		}
		return false;
	}

	public static int BirdsEntered(BattleGameData battle)
	{
		if (battle.m_BirdsEnteredCount > 0)
		{
			return battle.m_BirdsEnteredCount;
		}
		List<ABH.GameDatas.Interfaces.ICombatant> birds;
		if (battle.m_CombatantsPerFaction != null && battle.m_CombatantsPerFaction.TryGetValue(Faction.Birds, out birds))
		{
			return birds.Count(b => b is BirdCombatant && b.summoningType != SummoningType.Summoned);
		}
		return 0;
	}

	public static bool IsMet(StarCondition star, BattleGameData battle)
	{
		var progress = battle.m_StarProgress ?? new Progress();
		switch (star.Type)
		{
		case StarConditionType.OnlyXBirds:
			return BirdsEntered(battle) <= star.Value;
		case StarConditionType.MaxAttackKills:
			return progress.AttackKills <= star.Value;
		case StarConditionType.KeepHealthAbove:
		{
			if (star.Value <= 0)
			{
				return !progress.DamageByBird.Any(p => p.Value > 0f && MatchesBird(star, p.Key));
			}
			var threshold = star.Value / 100f;
			return !progress.LowestHealth.Any(p => p.Value < threshold && MatchesBird(star, p.Key));
		}
		case StarConditionType.MaxDamageTaken:
			return Mathf.RoundToInt(progress.DamageTaken) <= Mathf.Max(0, star.Value);
		case StarConditionType.TurnsUnder:
			return progress.Turns < star.Value;
		case StarConditionType.WaveTurnsUnder:
			return Mathf.Max(progress.MostWaveTurns, progress.WaveTurns) < star.Value;
		case StarConditionType.MaxSupportUses:
		case StarConditionType.MaxAttackUses:
		{
			var uses = star.Type == StarConditionType.MaxSupportUses ? progress.SupportUses : progress.AttackUses;
			var count = uses.Where(p => MatchesBird(star, p.Key)).Sum(p => p.Value);
			return star.Value >= 0 ? count <= star.Value : count > -star.Value;
		}
		default:
			return false;
		}
	}

	// ---- Progress of the running battle (BattleGameData.m_StarProgress) ----

	// What the condition stars look at, gathered while the battle runs. Birds are keyed by their base bird
	// (BirdBalancingData.LocaId: every Red class is "bird_red", every McCool "bird_merchant").
	public class Progress
	{
		// Pigs defeated while a bird's attack move was being used
		public int AttackKills;

		// Health the birds lost, in total and per bird
		public float DamageTaken;

		public readonly Dictionary<string, float> DamageByBird = new Dictionary<string, float>();

		// Lowest health fraction each bird was at
		public readonly Dictionary<string, float> LowestHealth = new Dictionary<string, float>();

		// Birds' turns ended in the battle / in the current wave; the most one wave took
		public int Turns;

		public int WaveTurns;

		public int MostWaveTurns;

		public readonly Dictionary<string, int> AttackUses = new Dictionary<string, int>();

		public readonly Dictionary<string, int> SupportUses = new Dictionary<string, int>();

		// The bird whose attack move is running (null otherwise)
		public ICombatant AttackingBird;
	}

	// The battle being played: combatants report their health changes here (BaseCombatant.CurrentHealth)
	private static BattleGameData s_Battle;

	public static void Begin(BattleGameData battle)
	{
		s_Battle = battle;
		battle.m_StarProgress = new Progress();
	}

	// Short names usable as a condition's NameId
	private static readonly Dictionary<string, string> s_BirdAliases = new Dictionary<string, string>
	{
		{ "red", "bird_red" },
		{ "chuck", "bird_yellow" },
		{ "matilda", "bird_white" },
		{ "bomb", "bird_black" },
		{ "blues", "bird_blue" },
		{ "mccool", "bird_merchant" },
		{ "piggy_mccool", "bird_merchant" }
	};

	public static bool IsAllBirds(StarCondition star)
	{
		return star == null || string.IsNullOrEmpty(star.NameId) || star.NameId.Equals("all", System.StringComparison.OrdinalIgnoreCase) || star.NameId.Equals("bird_all", System.StringComparison.OrdinalIgnoreCase);
	}

	// Base bird of a NameId: an alias, a bird class ("bird_red_knight") or the base bird itself
	public static string BirdKey(string nameId)
	{
		if (string.IsNullOrEmpty(nameId))
		{
			return nameId;
		}
		string alias;
		if (s_BirdAliases.TryGetValue(nameId.ToLowerInvariant(), out alias))
		{
			return alias;
		}
		try
		{
			BirdBalancingData bird;
			if (DIContainerBalancing.Service != null && DIContainerBalancing.Service.TryGetBalancingData(nameId, out bird) && bird != null && !string.IsNullOrEmpty(bird.LocaId))
			{
				return bird.LocaId;
			}
		}
		catch (System.Exception)
		{
		}
		return nameId;
	}

	private static string BirdKey(ICombatant combatant)
	{
		var bird = combatant as BirdCombatant;
		if (bird == null)
		{
			return null;
		}
		var model = bird.CharacterModel as BirdGameData;
		if (model == null || model.BalancingData == null)
		{
			return bird.CombatantNameId;
		}
		var balancing = model.BalancingData;
		return !string.IsNullOrEmpty(balancing.LocaId) ? balancing.LocaId : balancing.NameId;
	}

	private static bool MatchesBird(StarCondition star, string key)
	{
		return IsAllBirds(star) || BirdKey(star.NameId) == key;
	}

	private static bool InBattle(BattleGameData battle, ICombatant combatant, Faction faction)
	{
		List<ICombatant> list;
		return battle.m_CombatantsPerFaction != null && battle.m_CombatantsPerFaction.TryGetValue(faction, out list) && list.Contains(combatant);
	}

	// Every health change of every combatant (BaseCombatant.CurrentHealth setter)
	public static void OnHealthChanged(ICombatant combatant, float oldHealth, float newHealth, float maxHealth)
	{
		var battle = s_Battle;
		if (battle == null || battle.m_StarProgress == null || newHealth >= oldHealth)
		{
			return;
		}
		var progress = battle.m_StarProgress;
		if (combatant.CombatantFaction == Faction.Pigs)
		{
			if (oldHealth > 0f && newHealth <= 0f && progress.AttackingBird != null && (combatant is PigCombatant || combatant is BossCombatant) && InBattle(battle, combatant, Faction.Pigs))
			{
				progress.AttackKills++;
			}
			return;
		}
		if (combatant.CombatantFaction != Faction.Birds || combatant.summoningType == SummoningType.Summoned || !InBattle(battle, combatant, Faction.Birds))
		{
			return;
		}
		var key = BirdKey(combatant);
		if (key == null)
		{
			return;
		}
		var lost = Mathf.Min(oldHealth, maxHealth) - Mathf.Max(0f, newHealth);
		if (lost > 0f)
		{
			progress.DamageTaken += lost;
			float sum;
			progress.DamageByBird.TryGetValue(key, out sum);
			progress.DamageByBird[key] = sum + lost;
		}
		var fraction = maxHealth > 0f ? Mathf.Max(0f, newHealth) / maxHealth : 0f;
		float lowest;
		if (!progress.LowestHealth.TryGetValue(key, out lowest) || fraction < lowest)
		{
			progress.LowestHealth[key] = fraction;
		}
	}

	// A combatant starts a move (CharacterControllerBattleGround, after the move is final)
	public static void OnSkillStarted(BattleGameData battle, ICombatant combatant, SkillBattleDataBase skill)
	{
		var progress = battle != null ? battle.m_StarProgress : null;
		if (progress == null)
		{
			return;
		}
		// A move cut short never reported its end: whatever runs now is not that attack
		progress.AttackingBird = null;
		var key = BirdKey(combatant);
		if (key == null || skill == null || skill.m_IsRageSkill || combatant.CombatantFaction != Faction.Birds)
		{
			return;
		}
		var type = skill.Model.Balancing.TargetType;
		Dictionary<string, int> uses;
		if (type == SkillTargetTypes.Attack || type == SkillTargetTypes.Combo)
		{
			uses = progress.AttackUses;
			if (type == SkillTargetTypes.Attack)
			{
				progress.AttackingBird = combatant;
			}
		}
		else if (type == SkillTargetTypes.Support)
		{
			uses = progress.SupportUses;
		}
		else
		{
			return;
		}
		int count;
		uses.TryGetValue(key, out count);
		uses[key] = count + 1;
	}

	public static void OnSkillFinished(BattleGameData battle, ICombatant combatant)
	{
		var progress = battle != null ? battle.m_StarProgress : null;
		if (progress != null && progress.AttackingBird == combatant)
		{
			progress.AttackingBird = null;
		}
	}

	// The birds' turn is over (BattleMgr, right before the pigs' turn). A wave or battle won at that moment has
	// already reset / stopped the count, so it doesn't go up.
	public static void OnBirdsTurnEnded(BattleGameData battle)
	{
		var progress = battle != null ? battle.m_StarProgress : null;
		if (progress == null)
		{
			return;
		}
		progress.AttackingBird = null;
		if (battle.AllDeadOfFaction(Faction.Pigs))
		{
			return;
		}
		progress.Turns++;
		progress.WaveTurns++;
		progress.MostWaveTurns = Mathf.Max(progress.MostWaveTurns, progress.WaveTurns);
	}

	// The last pig of a wave fell (BattleService.HandleNextWaveOrFinishBattle)
	public static void OnWaveCleared(BattleGameData battle)
	{
		if (battle != null && battle.m_StarProgress != null)
		{
			battle.m_StarProgress.WaveTurns = 0;
			battle.m_StarProgress.AttackingBird = null;
		}
	}

	// Earned flag per star position for a won battle. Nothing is guaranteed: a win can earn 0 stars.
	public static bool[] Evaluate(BattleGameData battle, int scorePerStar)
	{
		var earned = new bool[Count];
		for (var i = 0; i < Count; i++)
		{
			var star = Get(battle.Balancing, i);
			earned[i] = star != null ? IsMet(star, battle) : battle.m_BattleEndData.m_Score >= scorePerStar * (i + 1);
		}
		return earned;
	}

	// Earned flags of a finished battle; older results without flags count the first N stars
	public static bool[] Earned(BattleEndGameData end)
	{
		if (end.m_StarsEarned != null && end.m_StarsEarned.Length == Count)
		{
			return end.m_StarsEarned;
		}
		var earned = new bool[Count];
		for (var i = 0; i < Count; i++)
		{
			earned[i] = i < end.m_BattlePerformanceStars;
		}
		return earned;
	}

	// Icon texture in Resources/UI. onStar = the variant with a dark rim for drawing on top of a star.
	public static string IconName(StarCondition star, bool onStar)
	{
		if (star == null)
		{
			return null;
		}
		string name;
		switch (star.Type)
		{
		case StarConditionType.OnlyXBirds:
			name = "StarReq_OnlyXBirds";
			break;
		default:
			return null;
		}
		return onStar ? name + "_Star" : name;
	}

	public static Texture2D Icon(StarCondition star, bool onStar)
	{
		var name = IconName(star, onStar);
		if (name == null)
		{
			return null;
		}
		Texture2D texture;
		if (!s_Icons.TryGetValue(name, out texture) || texture == null)
		{
			texture = Resources.Load<Texture2D>("UI/" + name);
			s_Icons[name] = texture;
		}
		return texture;
	}

	// Icon baked onto a star sprite's face in its perspective: Resources/UI/<Icon>_On_<Sprite>.png, the sprite's own
	// size (ArtSource/StarConditions/star_faces.py). Desaturated sprites use the coloured sprite's bake.
	public static Texture2D IconOnSprite(StarCondition star, string spriteName)
	{
		var icon = IconName(star, false);
		if (icon == null || string.IsNullOrEmpty(spriteName))
		{
			return null;
		}
		var name = icon + "_On_" + spriteName.Replace("_Desaturated", string.Empty);
		Texture2D texture;
		if (!s_Icons.TryGetValue(name, out texture))
		{
			texture = Resources.Load<Texture2D>("UI/" + name);
			s_Icons[name] = texture;
		}
		return texture;
	}

	public const string NumberColor = "[ff0000]";

	// Score needed for the regular star at a position, given the score per star
	public static int ScoreForStar(int index, int scorePerStar)
	{
		return scorePerStar * (index + 1);
	}

	// Score per star before the battle. Exact for FixedMaximum / PvP. MaximumByStrength depends on the pigs that
	// actually spawn, so it is estimated (estimated = true): weighted waves fill up to the battle's StrengthPoints,
	// IgnoreStrength waves count their entries. Mirrors BattleService.getScorePerStarFromMaximum.
	public static int EstimateScorePerStar(BattleBalancingData balancing, int birds, out bool estimated)
	{
		estimated = false;
		var score = DIContainerBalancing.Service.GetBalancingData<ScoreBalancingData>("default_score");
		if (balancing == null || score == null)
		{
			return 0;
		}
		switch (balancing.ScoringStrategy)
		{
		case ScoringStrategy.FixedMaximum:
			return score.ScorePerStarNeeded;
		case ScoringStrategy.PvP:
			return score.ScorePerStarNeededPvP;
		}
		estimated = true;
		var strength = 0;
		if (balancing.BattleParticipantsIds != null)
		{
			foreach (var tableId in balancing.BattleParticipantsIds)
			{
				BattleParticipantTableBalancingData table;
				if (!DIContainerBalancing.Service.TryGetBalancingData(tableId, out table) || table == null)
				{
					strength += balancing.StrengthPoints;
					continue;
				}
				if (table.Type != BattleParticipantTableType.IgnoreStrength || table.BattleParticipants == null)
				{
					strength += balancing.StrengthPoints;
					continue;
				}
				foreach (var entry in table.BattleParticipants)
				{
					PigBalancingData pig;
					BossBalancingData boss;
					var amount = Mathf.Max(1, Mathf.RoundToInt(entry.Amount));
					if (DIContainerBalancing.Service.TryGetBalancingData(entry.NameId, out pig) && pig != null)
					{
						strength += pig.PigStrength * amount;
					}
					else if (DIContainerBalancing.Service.TryGetBalancingData(entry.NameId, out boss) && boss != null)
					{
						strength += boss.PigStrength * amount;
					}
				}
			}
		}
		return (strength * score.ScorePerStrengthPoint + score.ScorePerBird * Mathf.Max(1, birds)) / 4;
	}

	// Tooltip text with NGUI color codes (the condition's number in red). scoreText: the regular star's score
	// (null = no number known)
	public static string Description(StarCondition star, string scoreText)
	{
		if (star == null && !string.IsNullOrEmpty(scoreText))
		{
			const string scoreFallback = "Reach the score {value_1}.";
			var text = Application.isPlaying ? DIContainerInfrastructure.GetLocaService().Tr("star_condition_regular_score_tt", scoreFallback) : scoreFallback;
			return text.Replace("{value_1}", NumberColor + scoreText + "[-]");
		}
		return Description(star);
	}

	public static string Description(StarCondition star)
	{
		ABHLocaService loca = null;
		if (Application.isPlaying)
		{
			loca = DIContainerInfrastructure.GetLocaService();
		}
		if (star == null)
		{
			return loca != null ? loca.Tr("star_condition_regular_tt", "Reach the score for this star.") : "Reach the score for this star.";
		}
		switch (star.Type)
		{
		case StarConditionType.OnlyXBirds:
		{
			var one = star.Value == 1;
			var key = one ? "star_condition_onlyxbirds_one_tt" : "star_condition_onlyxbirds_tt";
			var fallback = one ? "Enter the battle\nwith only {value_1} bird." : "Enter the battle\nwith only {value_1} birds.";
			var text = loca != null ? loca.Tr(key, fallback) : fallback;
			return text.Replace("{value_1}", NumberColor + star.Value + "[-]");
		}
		case StarConditionType.MaxAttackKills:
			if (star.Value <= 0)
			{
				return Text(loca, "star_condition_maxattackkills_none_tt", "Don't defeat any pigs\nwith attack moves.", star);
			}
			return star.Value == 1
				? Text(loca, "star_condition_maxattackkills_one_tt", "Defeat at most {value_1} pig\nwith attack moves.", star)
				: Text(loca, "star_condition_maxattackkills_tt", "Defeat at most {value_1} pigs\nwith attack moves.", star);
		case StarConditionType.KeepHealthAbove:
			if (IsAllBirds(star))
			{
				return star.Value <= 0
					? Text(loca, "star_condition_nodamage_tt", "Don't take any damage.", star)
					: Text(loca, "star_condition_keephealthabove_all_tt", "Don't let any bird drop\nbelow {value_1}% health.", star);
			}
			return star.Value <= 0
				? Text(loca, "star_condition_keephealthabove_nodamage_tt", "Don't let {bird}\ntake any damage.", star)
				: Text(loca, "star_condition_keephealthabove_tt", "Don't let {bird} drop\nbelow {value_1}% health.", star);
		case StarConditionType.MaxDamageTaken:
			return star.Value <= 0
				? Text(loca, "star_condition_nodamage_tt", "Don't take any damage.", star)
				: Text(loca, "star_condition_maxdamagetaken_tt", "Don't take more than\n{value_1} damage.", star);
		case StarConditionType.TurnsUnder:
			return star.Value <= 1
				? Text(loca, "star_condition_turnsunder_one_tt", "Complete the level\nin a single turn.", star)
				: Text(loca, "star_condition_turnsunder_tt", "Complete the level in\nless than {value_1} turns.", star);
		case StarConditionType.WaveTurnsUnder:
			return star.Value <= 1
				? Text(loca, "star_condition_waveturnsunder_one_tt", "Complete every wave\nin a single turn.", star)
				: Text(loca, "star_condition_waveturnsunder_tt", "Complete every wave in\nless than {value_1} turns.", star);
		case StarConditionType.MaxSupportUses:
		case StarConditionType.MaxAttackUses:
			return UsesText(loca, star, star.Type == StarConditionType.MaxSupportUses ? "support" : "attack");
		default:
			return star.Type.ToString();
		}
	}

	// "Don't use Red's support ability more than 2 times." / negative Value: "Use Red's support ability more than 2 times."
	private static string UsesText(ABHLocaService loca, StarCondition star, string move)
	{
		var all = IsAllBirds(star);
		var times = Mathf.Abs(star.Value);
		var prefix = "star_condition_" + move + "uses";
		var key = prefix + (all ? "_all" : string.Empty);
		string fallback;
		if (star.Value == 0)
		{
			key += "_none_tt";
			fallback = all ? "Don't use any " + move + "\nabilities." : "Don't use {bird}'s\n" + move + " ability.";
		}
		else if (star.Value > 0)
		{
			key += times == 1 ? "_once_tt" : "_tt";
			fallback = (all ? "Don't use a " + move + " ability\n" : "Don't use {bird}'s " + move + "\nability ") + (times == 1 ? "more than once." : "more than {value_1} times.");
		}
		else
		{
			key += times == 1 ? "_min_once_tt" : "_min_tt";
			fallback = (all ? "Use " + move + " abilities\n" : "Use {bird}'s " + move + "\nability ") + (times == 1 ? "more than once." : "more than {value_1} times.");
		}
		return Text(loca, key, fallback, star, times);
	}

	private static string Text(ABHLocaService loca, string key, string fallback, StarCondition star)
	{
		return Text(loca, key, fallback, star, star.Value);
	}

	private static string Text(ABHLocaService loca, string key, string fallback, StarCondition star, int value)
	{
		var text = loca != null ? loca.Tr(key, fallback) : fallback;
		return text.Replace("{value_1}", NumberColor + value + "[-]").Replace("{bird}", BirdName(star.NameId, loca));
	}

	private static readonly Dictionary<string, string> s_BirdNameFallbacks = new Dictionary<string, string>
	{
		{ "bird_red", "Red" },
		{ "bird_yellow", "Chuck" },
		{ "bird_white", "Matilda" },
		{ "bird_black", "Bomb" },
		{ "bird_blue", "The Blues" },
		{ "bird_merchant", "Piggy McCool" }
	};

	public static string BirdName(string nameId, ABHLocaService loca)
	{
		var key = BirdKey(nameId);
		if (string.IsNullOrEmpty(key))
		{
			return string.Empty;
		}
		string fallback;
		if (!s_BirdNameFallbacks.TryGetValue(key, out fallback))
		{
			fallback = key;
		}
		return loca != null ? loca.Tr(key + "_name", fallback) : fallback;
	}
}
