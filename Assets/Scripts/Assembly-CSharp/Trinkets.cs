using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas;
using ABH.Shared.BalancingData;
using ABH.Shared.Generic;
using UnityEngine;

// Trinkets (InventoryItemType.Trinket, BasicItemBalancingData): stackable items, one per bird.
// - Owned copies = the item's ItemValue in the player inventory. The item is saved in the inventory's story item list
//   (InventoryGameData routes it to Items[Trinket] on load) and stays in the inventory at 0.
// - Which bird carries which trinket: player EquippedSkins "trinket:<bird NameId>" = "<trinket NameId>" (1 copy) or
//   "<trinket NameId>*<count>". A bird carries one kind of trinket, up to MaxPerBird copies of it.
// - A copy is "free" when owned > copies carried by all birds.
// - Any bird can carry any trinket unless AllowedBirds lists the trinket.
public static class Trinkets
{
	public const string EquippedKeyPrefix = "trinket:";

	public const string GoldTooth = "trinket_gold_tooth";

	// Infinite Hot Dog: the wearer gets a hot dog meter in battle (HotDogMeters.cs)
	public const string HotDog = "trinket_hot_dog";

	// Test stock for the hot dog: once per save, owned copies are raised to HotDogTestStock (never lowered).
	private const string HotDogTestGrantKey = "trinket_grant:hot_dog_test_3";

	private const int HotDogTestStock = 3;

	// Test stock: once per save, the gold tooth count is set to TestStockAmount (key in EquippedSkins; a new key
	// re-applies it to saves that had an earlier amount: 13 under "trinket_grant:gold_tooth_test").
	private const string TestGrantKey = "trinket_grant:gold_tooth_test_5";

	private const int TestStockAmount = 5;

	// Bird rules: a listed trinket can only be carried by these birds (bird NameIds). Unlisted: every bird.
	private static readonly Dictionary<string, string[]> AllowedBirds = new Dictionary<string, string[]>
	{
	};

	// Copies of one trinket a single bird can carry (default 1).
	private static readonly Dictionary<string, int> MaxCopiesPerBird = new Dictionary<string, int>
	{
		{ GoldTooth, 6 }
	};

	public static int MaxPerBird(string trinketId)
	{
		int max;
		return trinketId != null && MaxCopiesPerBird.TryGetValue(trinketId, out max) ? Mathf.Max(1, max) : 1;
	}

	private static PlayerGameData Player
	{
		get { return DIContainerInfrastructure.GetCurrentPlayer(); }
	}

	public static bool IsTrinketId(string nameId)
	{
		if (string.IsNullOrEmpty(nameId))
		{
			return false;
		}
		var balancing = DIContainerBalancing.GetInventoryItemBalancingDataPovider().GetBalancingData(nameId);
		return balancing != null && balancing.ItemType == InventoryItemType.Trinket;
	}

	public static bool IsAllowedFor(string trinketId, BirdGameData bird)
	{
		if (bird == null)
		{
			return false;
		}
		string[] birds;
		return !AllowedBirds.TryGetValue(trinketId, out birds) || birds.Contains(bird.BalancingData.NameId);
	}

	public static string GetEquippedId(BirdGameData bird)
	{
		int count;
		return GetEquipped(bird, out count);
	}

	// Copies of this trinket the bird carries (0 if it carries none or another trinket).
	public static int EquippedCount(BirdGameData bird, string trinketId)
	{
		int count;
		return GetEquipped(bird, out count) == trinketId && trinketId != null ? count : 0;
	}

	private static string GetEquipped(BirdGameData bird, out int count)
	{
		count = 0;
		var player = Player;
		string value;
		if (bird == null || player == null || player.Data.EquippedSkins == null || !player.Data.EquippedSkins.TryGetValue(EquippedKeyPrefix + bird.BalancingData.NameId, out value) || string.IsNullOrEmpty(value))
		{
			return null;
		}
		var star = value.LastIndexOf('*');
		if (star < 0)
		{
			count = 1;
			return value;
		}
		if (!int.TryParse(value.Substring(star + 1), out count) || count <= 0)
		{
			count = 0;
			return null;
		}
		return value.Substring(0, star);
	}

	// Sets the bird's trinket to count copies of trinketId (clamped to MaxPerBird); null or count <= 0 removes it.
	// Does not save.
	public static void SetEquipped(BirdGameData bird, string trinketId, int count)
	{
		if (string.IsNullOrEmpty(trinketId) || count <= 0)
		{
			SetEquipped(bird, null);
			return;
		}
		count = Mathf.Min(count, MaxPerBird(trinketId));
		SetEquipped(bird, count == 1 ? trinketId : trinketId + "*" + count);
	}

	// null removes the bird's trinket; a plain id is one copy. Does not save.
	private static void SetEquipped(BirdGameData bird, string value)
	{
		var player = Player;
		if (bird == null || player == null)
		{
			return;
		}
		if (player.Data.EquippedSkins == null)
		{
			player.Data.EquippedSkins = new Dictionary<string, string>();
		}
		var key = EquippedKeyPrefix + bird.BalancingData.NameId;
		if (string.IsNullOrEmpty(value))
		{
			player.Data.EquippedSkins.Remove(key);
		}
		else
		{
			player.Data.EquippedSkins[key] = value;
		}
	}

	public static int Owned(string trinketId)
	{
		var player = Player;
		if (player == null || player.InventoryGameData == null)
		{
			return 0;
		}
		var item = player.InventoryGameData.Items[InventoryItemType.Trinket].FirstOrDefault(i => string.Compare(i.ItemBalancing.NameId, trinketId, true) == 0);
		return item != null ? item.ItemValue : 0;
	}

	// The player's birds carrying this trinket, in party order (each bird once).
	public static List<BirdGameData> Carriers(string trinketId)
	{
		var player = Player;
		if (player == null || player.Birds == null)
		{
			return new List<BirdGameData>();
		}
		return player.Birds.Where(b => b != null && EquippedCount(b, trinketId) > 0).ToList();
	}

	// One entry per carried copy (a bird with 3 copies appears 3 times), in party order.
	public static List<BirdGameData> CarriedCopies(string trinketId)
	{
		var copies = new List<BirdGameData>();
		foreach (var bird in Carriers(trinketId))
		{
			for (var i = EquippedCount(bird, trinketId); i > 0; i--)
			{
				copies.Add(bird);
			}
		}
		return copies;
	}

	public static int Available(string trinketId)
	{
		return Mathf.Max(0, Owned(trinketId) - CarriedCopies(trinketId).Count);
	}

	// Bird head sprite in GenericElements ("Target_RedBird", ...).
	public static string BirdIconSprite(BirdGameData bird)
	{
		return "Target_" + bird.BalancingData.AssetId;
	}

	// Icon textures live in Resources/UI/Trinket_<AssetBaseId>.png.
	public static Texture2D Icon(IInventoryItemGameData item)
	{
		return item == null ? null : Resources.Load<Texture2D>("UI/Trinket_" + item.ItemBalancing.AssetBaseId);
	}

	// One-time test stock for this save. Returns true when it granted (caller saves).
	public static bool GrantTestTrinkets()
	{
		var player = Player;
		if (player == null || player.InventoryGameData == null)
		{
			return false;
		}
		if (player.Data.EquippedSkins == null)
		{
			player.Data.EquippedSkins = new Dictionary<string, string>();
		}
		var granted = GrantHotDogTestStock(player);
		if (player.Data.EquippedSkins.ContainsKey(TestGrantKey) || !IsTrinketId(GoldTooth))
		{
			return granted;
		}
		var owned = Owned(GoldTooth);
		if (owned < TestStockAmount)
		{
			DIContainerLogic.InventoryService.AddItem(player.InventoryGameData, 1, 1, GoldTooth, TestStockAmount - owned, "trinket_test_grant");
		}
		else if (owned > TestStockAmount)
		{
			DIContainerLogic.InventoryService.RemoveItem(player.InventoryGameData, GoldTooth, owned - TestStockAmount, "trinket_test_grant");
		}
		TrimToOwned(GoldTooth);
		player.Data.EquippedSkins[TestGrantKey] = TestStockAmount.ToString();
		return true;
	}

	private static bool GrantHotDogTestStock(PlayerGameData player)
	{
		if (player.Data.EquippedSkins.ContainsKey(HotDogTestGrantKey) || !IsTrinketId(HotDog))
		{
			return false;
		}
		var owned = Owned(HotDog);
		if (owned < HotDogTestStock)
		{
			DIContainerLogic.InventoryService.AddItem(player.InventoryGameData, 1, 1, HotDog, HotDogTestStock - owned, "trinket_test_grant");
		}
		player.Data.EquippedSkins[HotDogTestGrantKey] = HotDogTestStock.ToString();
		return true;
	}

	// When birds carry more copies than are owned, takes copies back (from the birds carrying the most, later birds
	// first). Does not save.
	public static void TrimToOwned(string trinketId)
	{
		var excess = CarriedCopies(trinketId).Count - Owned(trinketId);
		while (excess > 0)
		{
			var carriers = Carriers(trinketId);
			if (carriers.Count == 0)
			{
				return;
			}
			var most = carriers.Last(b => EquippedCount(b, trinketId) == carriers.Max(c => EquippedCount(c, trinketId)));
			SetEquipped(most, trinketId, EquippedCount(most, trinketId) - 1);
			excess--;
		}
	}
}
