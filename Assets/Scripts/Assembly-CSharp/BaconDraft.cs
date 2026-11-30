using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas;
using ABH.GameDatas.Battle;
using ABH.GameDatas.Interfaces;
using ABH.Shared.BalancingData;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using UnityEngine;

// Bacon Draft: an arena game mode. Each player brings one hero ally (a bird lent by an NPC friend, so far only Piggy
// McCool) and drafts story pigs from pairs of cards. A side loses when its hero ally falls; a fallen pig is replaced
// from that side's deck at the start of its next turn. The battle runs as an unranked PvP battle (IsPvP, no banners,
// IsBaconDraft); BaconDraftDirector plays the draft and the card visuals.
public static class BaconDraft
{
	public class HeroAllyDefinition
	{
		// The NPC friend lending the ally; the ally counts as unlocked while the player has that friend.
		public string FriendId;

		public string BirdNameId;
	}

	public static readonly List<HeroAllyDefinition> HeroAllies = new List<HeroAllyDefinition>
	{
		new HeroAllyDefinition { FriendId = ShowcaseCamps.PiggyMcCool, BirdNameId = "bird_merchant" }
	};

	// The card pool: 36 story pigs as 18 pairs of look-alikes. Each deal is a pair from this list.
	public static readonly string[][] PigPairs =
	{
		new[] { "pig_brute_brawler", "pig_brute_lassie" },
		new[] { "pig_brute_pirate", "pig_brute_battering" },
		new[] { "pig_caster_pyropig", "pig_caster_frostpig" },
		new[] { "pig_caster_lightningpig", "pig_caster_naturepig" },
		new[] { "pig_ghost_shipkobold", "pig_ghost_poltergeist" },
		new[] { "pig_minion_bird_catcher", "pig_ghost_willowhisp" },
		new[] { "pig_minion_rogue_leader_shield", "pig_knight_cactus" },
		new[] { "pig_moustache_big_boss", "pig_knight_guard_captain" },
		new[] { "pig_minion_rogue_shield", "pig_minion_rogue_dynamite" },
		new[] { "pig_minion_guard", "pig_minion_guard_fork" },
		new[] { "pig_minion_farmer_scythe", "pig_minion_turban_shield" },
		new[] { "pig_ninja_black", "pig_ninja_bowman" },
		new[] { "pig_moustache_foreman", "pig_moustache_chieftain" },
		new[] { "pig_ninja_red", "pig_minion_snowpig" },
		new[] { "pig_pigmies_forest", "pig_pigmies_ice" },
		new[] { "pig_pirate_airpirate", "pig_pirate_pirate" },
		new[] { "pig_shaman_shaman", "pig_forge_flying_pig" },
		new[] { "pig_minion_sportsman_a", "pig_ghost_ghost" },
		new[] { "pig_zombie_farmer_arena", "pig_rogue_dynamite_corn" },
		new[] { "pig_zombie_berserk_arena", "pig_knight_shogun" }
	};

	// Card names for pigs whose own names are the same as another card's (both guards are "Pig Guard").
	// ArtSource/BaconDraft/make_cards.py reads this list for the name ribbons.
	public static readonly Dictionary<string, string> CardNameOverrides = new Dictionary<string, string>
	{
		{ "pig_minion_guard", "Feather Guard" },
		{ "pig_minion_guard_fork", "Fork Guard" }
	};

	// Kinds of pig with at most one pair per match (matched by NameId prefix).
	public static readonly string[] OnePairPerMatch = { "pig_brute_", "pig_knight_" };

	public const int PairsPerPlayer = 3;

	public const int TeamSize = 3;

	public const string StageNameLocaKey = "bacon_draft_name";

	// Rewards are this share of a ranked match's.
	public const float RewardFactor = 0.5f;

	public static bool IsActive(BattleGameData battle)
	{
		return battle != null && battle.IsBaconDraft;
	}

	public static bool IsActive()
	{
		return IsActive(ClientInfo.CurrentBattleGameData);
	}

	public static bool IsDraftPig(ICombatant combatant)
	{
		return combatant is BaconDraftPigCombatant;
	}

	// A drafted pig on the player's side: the player gives it its moves like a bird.
	public static bool IsPlayerPig(ICombatant combatant)
	{
		return combatant is BaconDraftPigCombatant && combatant.CombatantFaction == Faction.Birds;
	}

	public static bool IsPlayerControlled(ICombatant combatant)
	{
		return combatant is BirdCombatant || IsPlayerPig(combatant);
	}

	// The player picked this combatant's target (a bird, or a Bacon Draft pig on the player's side): skills that would
	// pick a random target use the picked one instead, and do nothing to anyone else when it no longer qualifies.
	public static bool UsesPickedTarget(ICombatant combatant)
	{
		return combatant != null && combatant.CombatantFaction == Faction.Birds && IsPlayerControlled(combatant);
	}

	// The skill a player-controlled combatant uses on target's side: its attack on an enemy, its support on an ally.
	public static SkillBattleDataBase InputSkill(ICombatant combatant, bool ally)
	{
		if (combatant == null)
		{
			return null;
		}
		if (combatant is BaconDraftPigCombatant)
		{
			return combatant.GetSkill(ally ? 1 : 0);
		}
		var skills = combatant.GetSkills();
		var index = ally ? 1 : 0;
		return skills != null && skills.Count > index ? skills[index] : null;
	}

	public static bool IsHero(BattleGameData battle, ICombatant combatant)
	{
		return IsActive(battle) && combatant != null && !(combatant is BaconDraftPigCombatant) && !combatant.IsBanner;
	}

	public static ICombatant HeroOf(BattleGameData battle, Faction faction)
	{
		List<ICombatant> list;
		if (battle == null || !battle.m_CombatantsPerFaction.TryGetValue(faction, out list))
		{
			return null;
		}
		return list.FirstOrDefault(c => !(c is BaconDraftPigCombatant) && !c.IsBanner);
	}

	// Moves each player gets per turn (a move = one combatant's action).
	public const int MovesPerTurn = 3;

	// A side loses when all of its card pigs are gone: none standing, none left in its deck. The hero ally doesn't
	// count. Both out at once (a mutual blow) goes to the side whose turn it isn't.
	public static Faction EvaluateVictoryCondition(BattleGameData battle)
	{
		var director = BaconDraftDirector.Active;
		if (director == null || !director.TeamsReady)
		{
			return Faction.None;
		}
		var birdsDown = director.CardsLeft(Faction.Birds) <= 0;
		var pigsDown = director.CardsLeft(Faction.Pigs) <= 0;
		if (birdsDown && pigsDown)
		{
			var acting = battle.CurrentCombatant != null ? battle.CurrentCombatant.CombatantFaction : Faction.Birds;
			return acting == Faction.Birds ? Faction.Pigs : Faction.Birds;
		}
		if (birdsDown)
		{
			return Faction.Pigs;
		}
		if (pigsDown)
		{
			return Faction.Birds;
		}
		return Faction.None;
	}

	public static List<BirdGameData> GetUnlockedHeroAllies(PlayerGameData player)
	{
		var list = new List<BirdGameData>();
		if (player == null)
		{
			return list;
		}
		foreach (var definition in HeroAllies)
		{
			if (!IsUnlocked(player, definition))
			{
				continue;
			}
			var bird = CreateHeroAlly(definition, player.Data.Level);
			if (bird != null)
			{
				list.Add(bird);
			}
		}
		return list;
	}

	public static bool IsUnlocked(PlayerGameData player, HeroAllyDefinition definition)
	{
		BirdBalancingData balancing;
		if (!DIContainerBalancing.Service.TryGetBalancingData<BirdBalancingData>(definition.BirdNameId, out balancing))
		{
			return false;
		}
		var friends = player.SocialEnvironmentGameData != null ? player.SocialEnvironmentGameData.Friends : null;
		return friends != null && friends.ContainsKey(definition.FriendId);
	}

	// The ally exactly as it is lent everywhere else (friend-bird window, presets): a showcase ally comes from
	// ShowcaseCamps.CreateAllyBird, so it has the same level, mastery and the player's chosen Main Hand / Off Hand.
	public static BirdGameData CreateHeroAlly(HeroAllyDefinition definition, int playerLevel)
	{
		ShowcaseCampDefinition showcase;
		if (ShowcaseCamps.TryGet(definition.FriendId, out showcase) && showcase.Ally != null && showcase.Ally.BirdNameId == definition.BirdNameId)
		{
			return ShowcaseCamps.CreateAllyBird(showcase);
		}
		var level = playerLevel;
		var data = DIContainerLogic.SocialService.GetNPCBird(level, definition.FriendId, 1);
		if (data == null)
		{
			return null;
		}
		var bird = new BirdGameData(data);
		bird.IsNPC = true;
		return bird;
	}

	public static HeroAllyDefinition DefinitionFor(BirdGameData bird)
	{
		return bird == null ? null : HeroAllies.FirstOrDefault(h => h.BirdNameId == bird.BalancingData.NameId);
	}

	// count distinct pairs in random order; which card of a pair comes first is random too.
	// Every card of a match is a different pig with a different card name.
	public static List<string[]> DealPairs(System.Random random, int count)
	{
		var pairs = new List<string[]>();
		var pigs = new HashSet<string>();
		var names = new HashSet<string>();
		var kinds = new HashSet<string>();
		foreach (var pair in PigPairs.Where(p => p.All(IsKnownPig)).OrderBy(p => random.Next()))
		{
			if (pairs.Count >= count)
			{
				break;
			}
			var pairNames = pair.Select(PigName).ToList();
			if (pair.Any(pigs.Contains) || pairNames.Any(names.Contains) || pair.Distinct().Count() != pair.Length || pairNames.Distinct().Count() != pairNames.Count)
			{
				continue;
			}
			// One pair of brutes and one of knights at most.
			var pairKinds = OnePairPerMatch.Where(kind => pair.Any(id => id.StartsWith(kind))).ToList();
			if (pairKinds.Any(kinds.Contains))
			{
				continue;
			}
			kinds.UnionWith(pairKinds);
			pairs.Add(pair);
			pigs.UnionWith(pair);
			names.UnionWith(pairNames);
		}
		for (var i = 0; i < pairs.Count; i++)
		{
			pairs[i] = random.Next(2) == 0 ? new[] { pairs[i][0], pairs[i][1] } : new[] { pairs[i][1], pairs[i][0] };
		}
		return pairs;
	}

	// Brutes stand in the formation's top slot (BaconDraftDirector).
	public static bool IsBrute(string nameId)
	{
		return !string.IsNullOrEmpty(nameId) && nameId.StartsWith("pig_brute_");
	}

	// How big a pig stands (bigger first = higher up in the formation): its size class, brutes ahead of others of the
	// same class, then its scale.
	public static float SizeRank(string nameId)
	{
		PigBalancingData balancing;
		if (!DIContainerBalancing.Service.TryGetBalancingData<PigBalancingData>(nameId, out balancing))
		{
			return 0f;
		}
		var scale = balancing.SizeScale > 0f ? balancing.SizeScale : 1f;
		return (int)balancing.SizeType * 10f + (IsBrute(nameId) ? 5f : 0f) + scale;
	}

	public static bool IsKnownPig(string nameId)
	{
		PigBalancingData balancing;
		return DIContainerBalancing.Service.TryGetBalancingData<PigBalancingData>(nameId, out balancing);
	}

	public static int PigLevel()
	{
		var player = DIContainerInfrastructure.GetCurrentPlayer();
		return player != null ? Mathf.Max(1, player.Data.Level) : 1;
	}

	public static PigGameData CreatePigModel(string nameId, BattleGameData battle)
	{
		var level = PigLevel();
		return new PigGameData(nameId, level).SetDifficulties(level, battle != null ? battle.Balancing : null);
	}

	// How much the opponent wants a card (it picks the higher value, with some noise).
	public static float CardValue(string nameId)
	{
		PigBalancingData balancing;
		if (!DIContainerBalancing.Service.TryGetBalancingData<PigBalancingData>(nameId, out balancing))
		{
			return 0f;
		}
		var value = balancing.BaseHealth + balancing.BaseAttack * 6f;
		if (balancing.SkillNameIds != null && balancing.SkillNameIds.Count > 1)
		{
			value *= 1.1f;
		}
		if (!string.IsNullOrEmpty(balancing.PassiveSkillNameId))
		{
			value *= 1.05f;
		}
		return value;
	}

	public static string PigName(string nameId)
	{
		string cardName;
		if (CardNameOverrides.TryGetValue(nameId, out cardName))
		{
			return cardName;
		}
		PigBalancingData balancing;
		if (!DIContainerBalancing.Service.TryGetBalancingData<PigBalancingData>(nameId, out balancing))
		{
			return nameId;
		}
		return DIContainerInfrastructure.GetLocaService().GetCharacterName(balancing.LocaId);
	}

	// A ranked match's wheel table with every amount scaled by RewardFactor (at least 1).
	public static LootTableBalancingData ScaleRewards(LootTableBalancingData table)
	{
		if (table == null || table.LootTableEntries == null)
		{
			return table;
		}
		var scaled = new LootTableBalancingData
		{
			NameId = table.NameId,
			Type = table.Type,
			LootTableEntries = new List<LootTableEntry>()
		};
		foreach (var entry in table.LootTableEntries)
		{
			scaled.LootTableEntries.Add(new LootTableEntry
			{
				CurrentPlayerLevelDelta = entry.CurrentPlayerLevelDelta,
				LevelMaxExcl = entry.LevelMaxExcl,
				LevelMinIncl = entry.LevelMinIncl,
				NameId = entry.NameId,
				Probability = entry.Probability,
				Span = entry.Span,
				BaseValue = entry.BaseValue <= 0 ? entry.BaseValue : Mathf.Max(1, Mathf.RoundToInt(entry.BaseValue * RewardFactor))
			});
		}
		return scaled;
	}

	public static int ScaleReward(int value)
	{
		return value <= 0 ? value : Mathf.Max(1, Mathf.RoundToInt(value * RewardFactor));
	}
}
