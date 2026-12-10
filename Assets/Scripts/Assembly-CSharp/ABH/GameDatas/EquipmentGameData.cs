using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ABH.GameDatas.Interfaces;
using ABH.Shared.BalancingData;
using ABH.Shared.Generic;
using ABH.Shared.Interfaces;
using ABH.Shared.Models.Generic;
using ABH.Shared.Models.InventoryItems;
using UnityEngine;

namespace ABH.GameDatas
{
	public class EquipmentGameData : GameDataBase<EquipmentBalancingData, EquipmentData>, IInventoryItemGameData
	{
		private EquipmentBalancingData m_EquipmentItemBalancing;

		private SkillGameData m_SetItemSkill;

		private SkillGameData m_PvpSetItemSkill;

		private string m_PerkSignature;

		private EquipmentPerk m_EffectivePerk;

		private List<EquipmentPerk> m_BonusPerks;

		// The item's perk including upgrade blueprints; read this instead of the balancing perk.
		public EquipmentPerk Perk
		{
			get
			{
				RefreshUpgradedPerks();
				return m_EffectivePerk;
			}
		}

		// Extra perks granted by upgrade blueprints.
		public List<EquipmentPerk> BonusPerks
		{
			get
			{
				RefreshUpgradedPerks();
				return m_BonusPerks;
			}
		}

		// The item's perk followed by its bonus perks.
		public IEnumerable<EquipmentPerk> AllPerks
		{
			get
			{
				if (Perk != null)
				{
					yield return Perk;
				}
				foreach (var bonusPerk in BonusPerks)
				{
					yield return bonusPerk;
				}
			}
		}

		public EquipmentPerk FindPerk(PerkType type)
		{
			return AllPerks.FirstOrDefault(p => p.Type == type);
		}

		private void RefreshUpgradedPerks()
		{
			// McCool's blueprintless shield upgrades change the bonus perks without touching the item's data
			var signature = UpgradeBlueprints.UpgradeSignature(Data) + MerchantShieldUpgrades.GetPerkSignature(Data);
			if (m_BonusPerks != null && m_PerkSignature == signature)
			{
				return;
			}
			m_PerkSignature = signature;
			m_EffectivePerk = UpgradeBlueprints.GetEffectivePerk(BalancingData.Perk, Data);
			m_BonusPerks = UpgradeBlueprints.GetBonusPerks(Data);
		}

		public IInventoryItemBalancingData ItemBalancing
		{
			get
			{
				return BalancingData;
			}
		}

		public IInventoryItemData ItemData
		{
			get
			{
				return Data;
			}
		}

		public int ItemValue
		{
			get
			{
				return Data.Value;
			}
			set
			{
				Data.Value = value;
			}
		}

		public float ItemMainStat
		{
			get
			{
				return GetItemMainStat(this);
			}
		}

		public SkillGameData PrimarySkill
		{
			get
			{
				return null;
			}
		}

		public SkillGameData SecondarySkill
		{
			get
			{
				return null;
			}
		}

		public int EnchantmentLevel
		{
			get
			{
				return Data.EnchantmentLevel;
			}
			set
			{
				Data.EnchantmentLevel = value;
			}
		}

		public bool IsAncient
		{
			get
			{
				return Data.IsAncient;
			}
			set
			{
				Data.IsAncient = value;
			}
		}
		
		public float EnchantmentProgress
		{
			get
			{
				return Data.EnchantmentProgress;
			}
			set
			{
				Data.EnchantmentProgress = value;
			}
		}

		public EquipmentBalancingData CorrespondingSetItem
		{
			get
			{
				if (!IsSetItem)
				{
					return null;
				}
				if (m_EquipmentItemBalancing != null)
				{
					return m_EquipmentItemBalancing;
				}
				var partner = string.IsNullOrEmpty(BalancingData.CorrespondingSetItemId) ? CustomEquipmentSets.GetPartnerNameId(BalancingData.NameId) : BalancingData.CorrespondingSetItemId;
				DIContainerBalancing.Service.TryGetBalancingData<EquipmentBalancingData>(partner, out m_EquipmentItemBalancing);
				return m_EquipmentItemBalancing;
			}
		}

		public SkillGameData SetItemSkill
		{
			get
			{
				if (!IsSetItem)
				{
					return null;
				}
				if (m_SetItemSkill != null)
				{
					return m_SetItemSkill;
				}
				DebugLog.Log("Set Item Skill Name Id: " + SetItemSkillNameId);
				m_SetItemSkill = new SkillGameData(SetItemSkillNameId);
				return m_SetItemSkill;
			}
		}

		public SkillGameData PvpSetItemSkill
		{
			get
			{
				if (!IsSetItem)
				{
					return null;
				}
				if (m_PvpSetItemSkill != null)
				{
					return m_PvpSetItemSkill;
				}
				if (string.IsNullOrEmpty(BalancingData.PvpSetItemSkill))
				{
					m_PvpSetItemSkill = new SkillGameData(SetItemSkillNameId);
				}
				else
				{
					m_PvpSetItemSkill = new SkillGameData(BalancingData.PvpSetItemSkill);
				}
				return m_PvpSetItemSkill;
			}
		}

		// Vanilla sets come from the balancing; pairs outside the gacha set system (Piggy McCool's Glass Cannon) from
		// CustomEquipmentSets.
		public bool IsSetItem
		{
			get
			{
				return !string.IsNullOrEmpty(BalancingData.CorrespondingSetItemId) || CustomEquipmentSets.GetPartnerNameId(BalancingData.NameId) != null;
			}
		}

		// Only the balancing-defined sets of the gacha (not CustomEquipmentSets pairs).
		public bool IsGachaSetItem
		{
			get
			{
				return !string.IsNullOrEmpty(BalancingData.CorrespondingSetItemId);
			}
		}

		private string SetItemSkillNameId
		{
			get
			{
				return string.IsNullOrEmpty(BalancingData.SetItemSkill) ? CustomEquipmentSets.GetSetSkillNameId(BalancingData.NameId) : BalancingData.SetItemSkill;
			}
		}

		public bool IsRanged
		{
			get
			{
				return BalancingData.IsRanged;
			}
		}

		public string Name
		{
			get
			{
				return BalancingData.LocaBaseId + "_" + Data.Level.ToString("00");
			}
		}

		public string ItemAssetName
		{
			get
			{
				return GetItemAssetId(this);
			}
		}

		public string ProjectileAssetName
		{
			get
			{
				return GetProjectileAssetId(this);
			}
		}

		public string ItemLocalizedName
		{
			get
			{
				return GetFinalEquipmentName(BalancingData, Data.Level, Data.ItemSource, Data.IsAncient);
			}
		}

		public string ItemLocalizedDesc
		{
			get
			{
				var dictionary = new Dictionary<string, string>();
				dictionary.Add("{value_1}", ItemMainStat.ToString("0"));
				return DIContainerInfrastructure.GetLocaService().GetEquipmentDesc(BalancingData.LocaBaseId, dictionary);
			}
		}

		public string ItemIconAtlasName
		{
			get
			{
				return string.Empty;
			}
		}

		[method: MethodImpl(32)]
		public event Action<IInventoryItemGameData, float> ItemDataChanged;

		public EquipmentGameData(string nameId)
			: base(nameId)
		{
		}

		public EquipmentGameData(EquipmentData instance)
			: base(instance)
		{
		}

		protected override EquipmentData CreateNewInstance(string nameId)
		{
			return new EquipmentData();
		}

		public void RaiseItemDataChanged(float delta)
		{
			if (this.ItemDataChanged != null)
			{
				this.ItemDataChanged(this, delta);
			}
		}

		public float GetItemMainStatWithEnchantmentLevel(int enchantmentLevel)
		{
			return GetItemMainStat(this, enchantmentLevel);
		}

		public bool IsValidForBird(BirdGameData bird)
		{
			if (string.IsNullOrEmpty(BalancingData.RestrictedBirdId))
			{
				return false;
			}
			return BalancingData.RestrictedBirdId.Equals(bird.BalancingData.NameId);
		}

		public static string GetRestrictedBirdIcon(EquipmentGameData equipmentGameData)
		{
			if (equipmentGameData == null)
			{
				return string.Empty;
			}
			switch (equipmentGameData.BalancingData.RestrictedBirdId)
			{
			case "bird_red":
				return "Target_RedBird";
			case "bird_yellow":
				return "Target_YellowBird";
			case "bird_white":
				return "Target_WhiteBird";
			case "bird_black":
				return "Target_BlackBird";
			case "bird_blue":
				return "Target_BlueBirds";
			default:
				DebugLog.Error("Unknown RestrictedBirdID : " + equipmentGameData.BalancingData.RestrictedBirdId);
				return string.Empty;
			}
		}

		public static string GetPerkIcon(EquipmentGameData equipmentGameData)
		{
			// Perk-less items (e.g. McCool's "No Off Hand") have no perk icon.
			if (equipmentGameData == null || equipmentGameData.Perk == null)
			{
				return string.Empty;
			}
			return GetPerkIconNameByPerk(equipmentGameData.Perk.Type);
		}

		// Shows the item's perk icon, or hides it together with the round slot it sits on (any sibling drawn with
		// Label_Round_XL) when the item has no perk.
		public static void ShowPerkIcon(UISprite icon, EquipmentGameData equipmentGameData)
		{
			if (icon == null)
			{
				return;
			}
			var spriteName = GetPerkIcon(equipmentGameData);
			var hasPerk = !string.IsNullOrEmpty(spriteName);
			if (hasPerk)
			{
				icon.spriteName = spriteName;
			}
			icon.gameObject.SetActive(hasPerk);
			var parent = icon.cachedTransform.parent;
			if (parent == null)
			{
				return;
			}
			foreach (Transform sibling in parent)
			{
				var slot = sibling.GetComponent<UISprite>();
				if (slot != null && slot != icon && slot.spriteName == "Label_Round_XL")
				{
					slot.gameObject.SetActive(hasPerk);
				}
			}
		}

		public static string GetPerkIcon(BannerItemGameData equipmentGameData)
		{
			if (equipmentGameData == null)
			{
				return string.Empty;
			}
			return GetPerkIconNameByPerk(equipmentGameData.GetPerkTypeOfSkill());
		}

		public static string GetPerkIconNameByPerk(PerkType perkType)
		{
			switch (perkType)
			{
			case PerkType.Bedtime:
				return "PassiveEffect_Bedtime";
			case PerkType.ChainAttack:
				return "PassiveEffect_ChainAttack";
			case PerkType.CriticalStrike:
				return "PassiveEffect_CriticalStrike";
			case PerkType.Dispel:
				return "PassiveEffect_Dispel";
			case PerkType.HocusPokus:
				return "PassiveEffect_HocusPocus";
			case PerkType.HocusPokusChiliDrain:
				return "PassiveEffect_HocusPocus";
			case PerkType.Might:
			case PerkType.Brilliance:
			case PerkType.Hype:
				return "PassiveEffect_Might";
			case PerkType.Dynamite:
				return "PassiveEffect_ChainAttack";
			case PerkType.StrikeOut:
				return "PassiveEffect_Vigor";
			case PerkType.GroundZero:
				return "PassiveEffect_CriticalStrike";
			case PerkType.Amplify:
				return "PassiveEffect_Balance";
			case PerkType.Vigor:
			case PerkType.Rally:
				return "PassiveEffect_Vigor";
			case PerkType.Vitality:
				return "PassiveEffect_Vitality";
			case PerkType.Bulwark:
				return "PassiveEffect_SoaringProtection";
			case PerkType.IncreaseHealing:
				return "PassiveEffect_Sweet";
			case PerkType.IncreaseRage:
				return "PassiveEffect_Balance";
			case PerkType.PhatLoot:
			case PerkType.CashStrike:
				return "Resource_Coin";
			default:
				return "Character_Health_Large";
			}
		}

		public static string GetFinalEquipmentName(EquipmentBalancingData balancing, int level, EquipmentSource source, bool isAncient)
		{
			var itemAssetOrLoca = GetItemAssetOrLoca(balancing, level, balancing.LocaBaseId);
			if (balancing.DirectAssetAndLoca)
			{
				return DIContainerInfrastructure.GetLocaService().GetEquipmentName(balancing.LocaBaseId, isAncient);
			}
			switch (source)
			{
			case EquipmentSource.Loot:
			case EquipmentSource.Crafting:
			case EquipmentSource.LootBird:
				itemAssetOrLoca += "_crafting";
				return DIContainerInfrastructure.GetLocaService().GetEquipmentName(itemAssetOrLoca, isAncient);
			case EquipmentSource.Gatcha:
				itemAssetOrLoca += "_gatcha";
				return DIContainerInfrastructure.GetLocaService().GetEquipmentName(itemAssetOrLoca, isAncient);
			case EquipmentSource.SetItem:
				DebugLog.Error("GetFinalEquipmentName for EquipmentSource.SetItem not implemented yet");
				return string.Empty;
			default:
				DebugLog.Error("Unknown EquipmentSourceType " + source);
				return string.Empty;
			}
		}

		public static float GetItemMainStat(EquipmentGameData gameData, int enchantmentLevel = -1)
		{
			if (gameData == null)
				return 0f;

			if (enchantmentLevel == -1)
				enchantmentLevel = gameData.EnchantmentLevel;
			
			var num = 0;
			if (gameData.BalancingData.StatPerQualityPercent != null)
			{
				num = gameData.BalancingData.StatPerQualityPercent.Count <= gameData.Data.Quality
					? gameData.BalancingData.StatPerQualityPercent[gameData.BalancingData.StatPerQualityPercent.Count - 1]
					: gameData.BalancingData.StatPerQualityPercent[gameData.Data.Quality];
			}

			float num2 = num > 0 ? 1 : 0;
			var num3 = Mathf.Round(gameData.BalancingData.BaseStat + gameData.BalancingData.BaseStat * (gameData.BalancingData.StatPerLevel / 100f) * (float)(gameData.Data.Level - 1));
			var num4 = gameData.Data.Quality <= 0 ? 0f : num3 * ((float)num / (float)gameData.Data.Quality / 100f);
			var num5 = DIContainerLogic.EnchantmentLogic.GetBalancing(enchantmentLevel).StatsBoost / 100f;
			var num6 = num3 + gameData.BalancingData.StatPerQuality * (float)gameData.Data.Quality + Mathf.Max(Mathf.Round(num4 * (float)gameData.Data.Quality), num2 * (float)gameData.Data.Quality);
			if (gameData.Data.IsAncient)
			{
				num6 += num6 * (DIContainerBalancing.GameConstantsBalancingDataProvider.AncientEquipmentStatsBoost / 100f);
			}
			if (enchantmentLevel > 0)
			{
				num6 += num6 * num5;
			}
			return ApplyDynamiteToMainStat(gameData, UpgradeBlueprints.ApplyToMainStat(gameData.Data, num6));
		}

		// A Dynamite main hand's throw only hits with PerkValue% of the bird's attack. That loss is shown as part of the
		// weapon's damage instead (so equipment comparisons show it) and the throw itself hits with 100%:
		// f * (bird + weapon) == bird + (f * weapon - (1 - f) * bird), with the bird's base attack at the item's level.
		// Class mastery, skins and Might all multiply the whole attack, so they keep the same ratio.
		private static float ApplyDynamiteToMainStat(EquipmentGameData gameData, float stat)
		{
			var dynamite = gameData.FindPerk(PerkType.Dynamite);
			BirdBalancingData bird;
			if (dynamite == null || dynamite.PerkValue <= 0f || dynamite.PerkValue >= 100f || !DIContainerBalancing.Service.TryGetBalancingData<BirdBalancingData>(gameData.BalancingData.RestrictedBirdId, out bird))
			{
				return stat;
			}
			var factor = dynamite.PerkValue / 100f;
			var birdAttack = Mathf.Round(bird.BaseAttack + bird.BaseAttack * (bird.PerLevelAttack / 100f) * (gameData.Data.Level - 1));
			return Mathf.Max(0f, Mathf.Round(stat * factor - (1f - factor) * birdAttack));
		}

		private string GetItemAssetId(EquipmentGameData eqgd)
		{
			var assetBaseId = eqgd.ItemBalancing.AssetBaseId;
			if (Data.IsAncient)
			{
				assetBaseId += "_Ancient";
			}
			return GetItemAssetOrLoca(eqgd.BalancingData, eqgd.Data.Level, assetBaseId);
		}

		private static string GetItemAssetOrLoca(EquipmentBalancingData eqbd, int level, string baseId)
		{
			if (string.IsNullOrEmpty(eqbd.RestrictedBirdId) || eqbd.DirectAssetAndLoca)
			{
				return baseId;
			}
			if (level >= 0 && (eqbd.ItemType == InventoryItemType.MainHandEquipment || eqbd.ItemType == InventoryItemType.OffHandEquipment))
			{
				var assetAndLocaBaseLevel = GetAssetAndLocaBaseLevel(eqbd, level);
				return baseId + "_" + ((assetAndLocaBaseLevel - 1) / 3 % eqbd.AssetCycleCount + 1).ToString("00");
			}
			return baseId;
		}

		private static int GetAssetAndLocaBaseLevel(EquipmentBalancingData eqbd, int level)
		{
			var num = level + eqbd.AssetLevelOffset;
			if (num <= 0)
			{
				num = eqbd.AssetCycleCount * 3 + num;
			}
			return num;
		}

		private string GetProjectileAssetId(EquipmentGameData eqgd)
		{
			if (!eqgd.BalancingData.IsRanged)
			{
				return string.Empty;
			}
			if (eqgd.BalancingData.DirectProjectileAssetAndLoca)
			{
				return eqgd.BalancingData.ProjectileAssetId;
			}
			if (eqgd.ItemData.Level >= 0 && eqgd.ItemBalancing.ItemType == InventoryItemType.MainHandEquipment)
			{
				// The projectile matches the weapon's model: a fixed-model weapon (MainHand_Bow_01) fires its own number,
				// level-based ones follow the model's cycle
				var assetBaseId = eqgd.ItemBalancing.AssetBaseId;
				var suffix = assetBaseId != null ? assetBaseId.LastIndexOf('_') : -1;
				int modelNumber;
				if (eqgd.BalancingData.DirectAssetAndLoca && suffix >= 0 && int.TryParse(assetBaseId.Substring(suffix + 1), out modelNumber))
				{
					return eqgd.BalancingData.ProjectileAssetId + "_" + modelNumber.ToString("00");
				}
				var num = GetAssetAndLocaBaseLevel(eqgd.BalancingData, eqgd.ItemData.Level);
				return eqgd.BalancingData.ProjectileAssetId + "_" + ((num - 1) / 3 % eqgd.BalancingData.AssetCycleCount + 1).ToString("00");
			}
			if (eqgd.ItemData.Level >= 0 && eqgd.ItemBalancing.ItemType == InventoryItemType.OffHandEquipment)
			{
				var num2 = eqgd.ItemData.Level + eqgd.BalancingData.AssetLevelOffset;
				if (num2 <= 0)
				{
					num2 = 24 + num2;
				}
				return eqgd.BalancingData.ProjectileAssetId + "_" + ((num2 - 1) / 3 % 8 + 1).ToString("00");
			}
			return eqgd.BalancingData.ProjectileAssetId;
		}

		internal static string GetPerkName(EquipmentGameData item)
		{
			if (item.Perk == null)
			{
				return string.Empty;
			}
			return DIContainerInfrastructure.GetLocaService().GetPerkName(item.Perk.Type);
		}

		internal static string GetPerkDesc(EquipmentGameData item)
		{
			var text = item.Perk != null ? GetPerkDesc(item.Perk) : string.Empty;
			foreach (var bonusPerk in item.BonusPerks)
			{
				text += "\n[c8a000]" + DIContainerInfrastructure.GetLocaService().GetPerkName(bonusPerk.Type) + ":[-] " + GetPerkDesc(bonusPerk);
			}
			var upgrades = UpgradeBlueprints.GetUpgradeSummary(item);
			if (!string.IsNullOrEmpty(upgrades))
			{
				text += "\n" + upgrades;
			}
			return text;
		}

		// The item's own perk text and upgrade summary, without the bonus perks (for views that show those separately,
		// BonusPerkRows).
		internal static string GetMainPerkDesc(EquipmentGameData item)
		{
			var text = item.Perk != null ? GetPerkDesc(item.Perk) : string.Empty;
			var upgrades = UpgradeBlueprints.GetUpgradeSummary(item);
			if (!string.IsNullOrEmpty(upgrades))
			{
				text += "\n" + upgrades;
			}
			return text;
		}

		internal static string GetPerkDesc(EquipmentPerk perk)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", UpgradeBlueprints.FormatValue(perk.ProbablityInPercent));
			dictionary.Add("{value_2}", UpgradeBlueprints.FormatValue(perk.PerkValue));
			dictionary.Add("{value_3}", UpgradeBlueprints.FormatValue(perk.PerkValue2));
			return DIContainerInfrastructure.GetLocaService().GetPerkDesc(perk.Type, dictionary);
		}

		public string ItemLocalizedTooltipDesc(InventoryGameData inventory)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", DIContainerLogic.InventoryService.GetItemValue(inventory, BalancingData.NameId).ToString("0"));
			return DIContainerInfrastructure.GetLocaService().GetItemTooltipDesc(BalancingData.LocaBaseId, dictionary);
		}

		public void ResetValue()
		{
			Data.Value = 1;
		}

		public bool IsSetCompleted(ICharacter bird)
		{
			return IsSetItem && (bird.OffHandItem.BalancingData.NameId == CorrespondingSetItem.NameId || bird.MainHandItem.BalancingData.NameId == CorrespondingSetItem.NameId);
		}

		public bool IsMaxEnchanted()
		{
			var enchantmentLevel = Data.EnchantmentLevel;
			var balancing = DIContainerLogic.EnchantmentLogic.GetBalancing(this);
			if (balancing == null)
			{
				return false;
			}
			if (IsSetItem)
			{
				return !balancing.SetAllowed;
			}
			if (Data.Quality == 0)
			{
				return !balancing.Stars0Allowed;
			}
			if (Data.Quality == 1)
			{
				return !balancing.Stars1Allowed;
			}
			if (Data.Quality == 2)
			{
				return !balancing.Stars2Allowed;
			}
			if (Data.Quality == 3)
			{
				return !balancing.Stars3Allowed;
			}
			return false;
		}

		public bool AllowEnchanting()
		{
			if (ItemBalancing.ItemType != InventoryItemType.MainHandEquipment && ItemBalancing.ItemType != InventoryItemType.OffHandEquipment && ItemBalancing.ItemType != InventoryItemType.Banner && ItemBalancing.ItemType != InventoryItemType.BannerEmblem && ItemBalancing.ItemType != InventoryItemType.BannerTip)
			{
				return false;
			}
			if (!DIContainerLogic.InventoryService.CheckForItem(DIContainerInfrastructure.GetCurrentPlayer().InventoryGameData, "unlock_enchantment"))
			{
				return false;
			}
			return true;
		}

		public Dictionary<string, int> GetScrapLoot()
		{
			if (Data.ScrapLoot == null)
			{
				Data.ScrapLoot = DIContainerLogic.CraftingService.GenerateScrapLootOnNewEquipment(Data.Level, EquipmentSource.Gatcha, BalancingData.NameId, BalancingData.ItemType);
			}
			if (Data.ScrapLoot == null)
			{
				return new Dictionary<string, int>();
			}
			var dictionary = new Dictionary<string, int>(Data.ScrapLoot);
			if (Data.EnchantmentLevel == 0)
			{
				return dictionary;
			}
			var num = 0;
			for (var i = 0; i < Data.EnchantmentLevel; i++)
			{
				var balancing = DIContainerLogic.EnchantmentLogic.GetBalancing(this, i);
				if (balancing != null)
				{
					num += (int)(balancing.ResourceCosts * balancing.ScrappingBonus / 100f);
				}
			}
			var num2 = dictionary.Keys.Where(k => k != "friendship_essence").Count();
			foreach (var key4 in Data.ScrapLoot.Keys)
			{
				if (key4 == "friendship_essence")
				{
					continue;
				}
				string key;
				int num3;
				if (key4 == "shard" && IsSetItem)
				{
					Dictionary<string, int> dictionary2;
					var dictionary3 = dictionary2 = dictionary;
					var key2 = key = key4;
					num3 = dictionary2[key];
					dictionary3[key2] = num3 + EnchantmentLevel;
					continue;
				}
				var num4 = 1f;
				var balancing2 = DIContainerLogic.EnchantmentLogic.GetBalancing(this);
				if (balancing2 != null)
				{
					num4 = GetBonusFromResource(key4, balancing2);
				}
				var num5 = (int)((float)(num / num2) / num4);
				Dictionary<string, int> dictionary4;
				var dictionary5 = dictionary4 = dictionary;
				var key3 = key = key4;
				num3 = dictionary4[key];
				dictionary5[key3] = num3 + num5;
			}
			return dictionary;
		}

		private float GetBonusFromResource(string resourceId, EnchantingBalancingData enchBalancing)
		{
			var balancingData = DIContainerBalancing.Service.GetBalancingData<CraftingItemBalancingData>(resourceId);

			switch (balancingData.ValueOfBaseItem)
			{
				case 2:
					return enchBalancing.Lvl2ResPoints;
				case 4:
					return enchBalancing.Lvl3ResPoints;
				case 8:
					return enchBalancing.BoosterResPoints;
				default:
					return enchBalancing.Lvl1ResPoints;
			}
		}
		
		public bool EqualsItem(IInventoryItemGameData item)
		{
			return item.ItemData.Quality == Data.Quality && 
			       item.IsAncient == Data.IsAncient && 
			       ItemData.Level == item.ItemData.Level && 
			       ItemBalancing.NameId == item.ItemBalancing.NameId && 
			       item.EnchantmentLevel == EnchantmentLevel;
		}
	}
}
