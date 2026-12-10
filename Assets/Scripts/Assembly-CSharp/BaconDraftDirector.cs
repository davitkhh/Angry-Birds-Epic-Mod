using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas;
using ABH.GameDatas.Battle;
using ABH.GameDatas.Battle.Skills;
using ABH.GameDatas.Interfaces;
using ABH.Shared.BalancingData;
using ABH.Shared.Generic;
using UnityEngine;

// Plays Bacon Draft (BaconDraft.cs) inside the arena battle: the intro of the two players' sides, the draft of three
// pairs of pig cards each, the pick of three of the six cards, the cards turning into the teams, the replacement of
// fallen pigs from each side's deck, and the cards' reactions at the end.
//
// Everything here is drawn by its own camera on layer 30 (rendered by no other camera), placed far below the battle.
// Its units are screen pixels at a 1080 pixel tall screen; x runs from -Width/2 to Width/2 and y from -540 to 540.
public class BaconDraftDirector : MonoBehaviour
{
	public const int Layer = 30;

	public const float Height = 1080f;

	private static readonly Vector3 Origin = new Vector3(0f, -90000f, 0f);

	// The arena's start tree plays ArenaBattleIntro this long after the battle starts; the intro waits for it.
	private const float IntroMusicDelay = 0.25f;

	// The intro's stages (synced to ArenaBattleIntro): both sides sweep in from off screen to OpeningCoverage, ease in
	// to PeakCoverage, then ease back to FinalCoverage.
	private const float IntroSweepTime = 1f;

	private const float IntroPushTime = 2f;

	private const float IntroSettleTime = 1.2f;

	// How far each side reaches, as a share of the screen width (the middle of its slanted edge).
	private const float OffScreenCoverage = -0.6f;

	private const float OpeningCoverage = 0.3f;

	private const float PeakCoverage = 0.4f;

	private const float FinalCoverage = 0.2f;

	// The edges run from top left to bottom right: x changes by this much per unit of y.
	public const float EdgeSlope = 0.9f;

	private const float ShadeAlpha = 0.62f;

	// Card scales (a card is 300 x 450 at scale 1).
	public const float CardWidth = 300f;

	public const float CardHeight = 450f;

	private const float PairScale = 1f;

	private const float HandScale = 0.42f;

	private const float DeckScale = 0.55f;

	private const float ChoiceScale = 0.72f;

	private const float FormationScale = 0.62f;

	// Space between a deck and the screen's side edge.
	private const float DeckMargin = 24f;

	// The decks peek in from the screen edges by this share of their height.
	private const float DeckPeek = 0.42f;

	// How much farther apart a team's spots are than the arena layout puts them (across, and in depth = up the
	// screen), and how far each team stands back from the battleground's centre.
	private const float FormationSpreadX = 1.35f;

	private const float FormationSpreadDepth = 1.3f;

	private const float FormationPushOut = 70f;

	// The most combatants standing on one side (summons stop there).
	private const int MaxPerSide = 6;

	private const float HoldTime = 0.45f;

	private const float TapSlop = 30f;

	private static readonly Color Blue = new Color32(13, 106, 156, 255);

	private static readonly Color BlueLight = new Color32(34, 138, 196, 255);

	private static readonly Color Red = new Color32(201, 40, 41, 255);

	private static readonly Color RedLight = new Color32(228, 72, 64, 255);

	private BattleMgr m_Battle;

	private Transform m_Root;

	private Camera m_Camera;

	private BaconDraftQuad m_Shade;

	private BaconDraftQuad m_Prompt;

	private BaconDraftSide m_PlayerSide;

	private BaconDraftSide m_EnemySide;

	private readonly List<BaconDraftCard> m_PlayerDeck = new List<BaconDraftCard>();

	private readonly List<BaconDraftCard> m_EnemyDeck = new List<BaconDraftCard>();

	private readonly List<BaconDraftCard> m_AllCards = new List<BaconDraftCard>();

	private readonly Dictionary<Faction, List<FallenSlot>> m_Fallen = new Dictionary<Faction, List<FallenSlot>>
	{
		{ Faction.Birds, new List<FallenSlot>() },
		{ Faction.Pigs, new List<FallenSlot>() }
	};

	private readonly System.Random m_Random = new System.Random();

	private int m_NextOrder = 1;

	private int m_Running;

	// Input: the card being pressed, and what a tap on a card means right now.
	private BaconDraftCard m_Pressed;

	private float m_PressTime;

	private Vector3 m_PressPosition;

	private bool m_HoldShown;

	private Transform m_OverlayAnchor;

	private Action<BaconDraftCard> m_OnTap;

	// The director of the Bacon Draft battle running now (BaconDraft.EvaluateVictoryCondition reads its decks).
	public static BaconDraftDirector Active { get; private set; }

	// The teams are on the field: from here on a side with no card pigs left loses.
	public bool TeamsReady { get; private set; }

	// Cards taken from a deck whose pig hasn't joined its side yet.
	private readonly Dictionary<Faction, int> m_InFlight = new Dictionary<Faction, int>
	{
		{ Faction.Birds, 0 },
		{ Faction.Pigs, 0 }
	};

	// The player's moves this turn (combatants that took an action), and the moves-left label.
	private readonly List<ICombatant> m_PlayerMoves = new List<ICombatant>();

	private bool m_PlayerMovesOpen;

	private BaconDraftQuad m_MovesLabel;

	private class FallenSlot
	{
		public ICombatant Dead;

		public Vector3 CachedPos;

		public Vector3 BodyOffset;

		public int Row;

		public float StartY;

		public int Initiative;
	}

	public float Width
	{
		get
		{
			return Height * Screen.width / Mathf.Max(1f, Screen.height);
		}
	}

	public static BaconDraftDirector For(BattleMgr battle)
	{
		var director = battle.GetComponent<BaconDraftDirector>();
		if (director == null)
		{
			director = battle.gameObject.AddComponent<BaconDraftDirector>();
			director.m_Battle = battle;
		}
		return director;
	}

	// ---------------------------------------------------------------- the draft

	public IEnumerator RunDraft()
	{
		Active = this;
		SetupRendering();
		var battle = m_Battle.Model;
		var playerHero = BaconDraft.HeroOf(battle, Faction.Birds);
		var enemyHero = BaconDraft.HeroOf(battle, Faction.Pigs);
		m_PlayerSide = BaconDraftSide.Create(this, m_Root, Faction.Birds, Blue, BlueLight, playerHero != null ? playerHero.CharacterModel : null, PlayerName());
		m_EnemySide = BaconDraftSide.Create(this, m_Root, Faction.Pigs, Red, RedLight, enemyHero != null ? enemyHero.CharacterModel : null, OpponentName());
		var pairs = BaconDraft.DealPairs(m_Random, BaconDraft.PairsPerPlayer * 2);
		// The arena's start tree plays ArenaBattleIntro after a short delay (IntroMusicDelay); the sides move to it.
		StartCoroutine(Fade(m_Shade, 0f, ShadeAlpha, 0.35f));
		yield return StartCoroutine(Wait(IntroMusicDelay));
		yield return StartCoroutine(PlayIntro());
		// The opponent drafts its pairs at its own pace, like a person would: it doesn't wait for the player's picks.
		var enemyPairs = pairs.Skip(BaconDraft.PairsPerPlayer).Take(BaconDraft.PairsPerPlayer).ToList();
		var enemyDrafted = false;
		StartCoroutine(EnemyDraft(enemyPairs, () => enemyDrafted = true));
		for (var round = 0; round < BaconDraft.PairsPerPlayer && round < pairs.Count; round++)
		{
			yield return StartCoroutine(RunRound(pairs[round]));
		}
		if (!enemyDrafted)
		{
			ShowPrompt("OpponentPicking");
			while (!enemyDrafted)
			{
				yield return null;
			}
			ShowPrompt(null);
		}
		yield return StartCoroutine(WaitForAnimations());
		yield return StartCoroutine(Wait(0.25f));
		// The sides leave and the battleground lights up again.
		StartCoroutine(Fade(m_Shade, ShadeAlpha, 0f, 0.6f));
		yield return StartCoroutine(SlideSides(m_PlayerSide.Coverage, OffScreenCoverage, m_EnemySide.Coverage, OffScreenCoverage, 0.6f, EaseIn));
		m_PlayerSide.gameObject.SetActive(false);
		m_EnemySide.gameObject.SetActive(false);
		// Both players choose their teams at the same time; the opponent takes its time like a person would.
		var playerTeam = new List<BaconDraftCard>();
		var enemyTeam = new List<BaconDraftCard>();
		var enemyDone = false;
		StartCoroutine(EnemyPicksTeam(enemyTeam, () => enemyDone = true));
		yield return StartCoroutine(PickTeam(playerTeam));
		if (!enemyDone)
		{
			ShowPrompt("OpponentPicking");
			while (!enemyDone)
			{
				yield return null;
			}
			ShowPrompt(null);
			yield return StartCoroutine(Wait(0.3f));
		}
		yield return StartCoroutine(BuildTeams(playerTeam, enemyTeam));
	}

	// As the arena's battle preparation names the two players.
	private static string PlayerName()
	{
		var player = DIContainerInfrastructure.GetCurrentPlayer();
		var eventName = player != null && player.SocialEnvironmentGameData != null ? player.SocialEnvironmentGameData.Data.EventPlayerName : null;
		if (!string.IsNullOrEmpty(eventName))
		{
			return DIContainerInfrastructure.GetLocaService().ReplaceUnmappableCharacters(eventName);
		}
		return DIContainerInfrastructure.GetLocaService().Tr("pvp_bps_user_name", "You");
	}

	private static string OpponentName()
	{
		var start = ClientInfo.CurrentBattleStartGameData;
		if (start != null && !string.IsNullOrEmpty(start.m_BaconDraftOpponentName))
		{
			return start.m_BaconDraftOpponentName;
		}
		return DIContainerInfrastructure.GetLocaService().Tr("gen_opponent_unkown", "Unnamed Player");
	}

	private IEnumerator PlayIntro()
	{
		var start = Time.unscaledTime;
		var total = IntroSweepTime + IntroPushTime + IntroSettleTime;
		while (true)
		{
			var t = Time.unscaledTime - start;
			float coverage;
			if (t < IntroSweepTime)
			{
				// A quick sweep in from off screen.
				coverage = Mathf.Lerp(OffScreenCoverage, OpeningCoverage, EaseOut(t / IntroSweepTime));
			}
			else if (t < IntroSweepTime + IntroPushTime)
			{
				coverage = Mathf.Lerp(OpeningCoverage, PeakCoverage, EaseInOut((t - IntroSweepTime) / IntroPushTime));
			}
			else
			{
				coverage = Mathf.Lerp(PeakCoverage, FinalCoverage, EaseInOut((t - IntroSweepTime - IntroPushTime) / IntroSettleTime));
			}
			m_PlayerSide.Coverage = coverage;
			m_EnemySide.Coverage = coverage;
			if (t >= total)
			{
				break;
			}
			yield return null;
		}
		m_PlayerSide.Coverage = FinalCoverage;
		m_EnemySide.Coverage = FinalCoverage;
		m_PlayerSide.PlayHeroCheer();
		m_EnemySide.PlayHeroCheer();
	}

	private IEnumerator SlideSides(float playerFrom, float playerTo, float enemyFrom, float enemyTo, float duration, Func<float, float> ease)
	{
		var start = Time.unscaledTime;
		while (true)
		{
			var k = Mathf.Clamp01((Time.unscaledTime - start) / duration);
			m_PlayerSide.Coverage = Mathf.Lerp(playerFrom, playerTo, ease(k));
			m_EnemySide.Coverage = Mathf.Lerp(enemyFrom, enemyTo, ease(k));
			if (k >= 1f)
			{
				break;
			}
			yield return null;
		}
	}

	private Vector2 PairPosition(int index)
	{
		return new Vector2(index == 0 ? -165f : 165f, index == 0 ? -25f : -45f);
	}

	private Vector2 EnemyHandPosition(int index)
	{
		return new Vector2(Width * 0.335f + (index == 0 ? -62f : 62f), 150f + (index == 0 ? 6f : -6f));
	}

	// One of the player's pairs: it flies in from the bottom edge face up; the picked card goes to the player's deck,
	// the other to the opponent's (face up: the player saw it).
	private IEnumerator RunRound(string[] playerPair)
	{
		var mine = new List<BaconDraftCard>();
		for (var i = 0; i < playerPair.Length; i++)
		{
			var card = CreateCard(playerPair[i], Faction.Birds, true, new Vector2(PairPosition(i).x, -Height / 2f - 300f), PairScale);
			mine.Add(card);
			Run(card.MoveTo(PairPosition(i), PairScale, i == 0 ? -3f : 3f, 0.45f, i * 0.08f));
		}
		yield return StartCoroutine(Wait(0.6f));
		ShowPrompt("PickOne");
		BaconDraftCard picked = null;
		m_OnTap = card =>
		{
			if (mine.Contains(card) && picked == null)
			{
				picked = card;
			}
		};
		while (picked == null)
		{
			yield return null;
		}
		m_OnTap = null;
		ShowPrompt(null);
		foreach (var card in mine)
		{
			card.SetHighlighted(false);
			AddToDeck(card, card == picked ? Faction.Birds : Faction.Pigs);
		}
		yield return StartCoroutine(Wait(0.55f));
	}

	// The opponent's pairs, one after another in its hand by the red side (face down to the player). It takes about as
	// long as a person to read two cards; its pick goes to its deck face down, the other to the player's face down.
	private IEnumerator EnemyDraft(List<string[]> enemyPairs, Action done)
	{
		try
		{
			foreach (var pair in enemyPairs)
			{
				var theirs = new List<BaconDraftCard>();
				for (var i = 0; i < pair.Length; i++)
				{
					var card = CreateCard(pair[i], Faction.Pigs, false, new Vector2(EnemyHandPosition(i).x, Height / 2f + 200f), HandScale);
					theirs.Add(card);
					Run(card.MoveTo(EnemyHandPosition(i), HandScale, i == 0 ? 7f : -7f, 0.45f, 0.1f + i * 0.08f));
				}
				yield return StartCoroutine(Wait(0.6f + 1.4f + (float)m_Random.NextDouble() * 2.4f));
				var enemyPick = theirs.OrderByDescending(c => BaconDraft.CardValue(c.NameId) * (0.85f + (float)m_Random.NextDouble() * 0.3f)).First();
				foreach (var card in theirs)
				{
					AddToDeck(card, card == enemyPick ? Faction.Pigs : Faction.Birds);
				}
				yield return StartCoroutine(Wait(0.55f));
			}
		}
		finally
		{
			done();
		}
	}

	private IEnumerator PickTeam(List<BaconDraftCard> team)
	{
		var cards = m_PlayerDeck.ToList();
		for (var i = 0; i < cards.Count; i++)
		{
			var column = i % 3;
			var row = i / 3;
			var pos = new Vector2((column - 1) * 235f, row == 0 ? 150f : -205f);
			if (!cards[i].FaceUp)
			{
				Run(cards[i].Flip(true, 0.25f));
			}
			cards[i].SetOrder(m_NextOrder++);
			Run(cards[i].MoveTo(pos, ChoiceScale, 0f, 0.45f, i * 0.05f));
		}
		yield return StartCoroutine(WaitForAnimations());
		ShowPrompt("PickThree", 455f);
		var done = false;
		m_OnTap = card =>
		{
			if (done || !cards.Contains(card))
			{
				return;
			}
			if (team.Contains(card))
			{
				team.Remove(card);
				card.SetHighlighted(false);
				Run(card.MoveTo(card.Position - new Vector2(0f, 24f), ChoiceScale, 0f, 0.12f, 0f));
			}
			else if (team.Count < BaconDraft.TeamSize)
			{
				team.Add(card);
				card.SetHighlighted(true);
				Run(card.MoveTo(card.Position + new Vector2(0f, 24f), ChoiceScale, 0f, 0.12f, 0f));
				card.PlayCheer();
			}
			// Three picked: the choice is final.
			done = team.Count >= BaconDraft.TeamSize;
		};
		while (!done)
		{
			yield return null;
		}
		m_OnTap = null;
		ShowPrompt(null);
		yield return StartCoroutine(Wait(0.5f));
		foreach (var card in team)
		{
			card.SetHighlighted(false);
			m_PlayerDeck.Remove(card);
		}
		// The others go back to the deck.
		LayoutDeck(Faction.Birds);
	}

	// The opponent's team, picked one card at a time while the player picks theirs: a look over the cards, then each
	// pick pulls its card a little out of the opponent's deck.
	private IEnumerator EnemyPicksTeam(List<BaconDraftCard> team, Action done)
	{
		var choice = m_EnemyDeck.OrderByDescending(c => BaconDraft.CardValue(c.NameId) * (0.8f + (float)m_Random.NextDouble() * 0.4f)).Take(BaconDraft.TeamSize).ToList();
		yield return StartCoroutine(Wait(1f + (float)m_Random.NextDouble()));
		foreach (var card in choice)
		{
			yield return StartCoroutine(Wait(0.9f + (float)m_Random.NextDouble() * 1.6f));
			team.Add(card);
			Run(card.MoveTo(card.Position + new Vector2(0f, -40f), card.Scale, card.Angle, 0.15f, 0f));
		}
		foreach (var card in team)
		{
			m_EnemyDeck.Remove(card);
		}
		done();
	}

	// The picked cards turn into the two teams: the cards take the pigs' spots, fly off to their side, and the teams
	// walk in.
	private IEnumerator BuildTeams(List<BaconDraftCard> playerTeam, List<BaconDraftCard> enemyTeam)
	{
		var battle = m_Battle.Model;
		var playerPigs = AddPigs(Faction.Birds, playerTeam);
		var enemyPigs = AddPigs(Faction.Pigs, enemyTeam);
		TeamsReady = true;
		// Rage from damage taken is measured against the team's starting health, taken when the battle was made (the
		// hero ally alone then): count the drafted pigs too, as a ranked match counts all its birds.
		battle.m_SumOfInitalHealth = 0;
		foreach (var combatant in battle.m_CombatantsPerFaction[Faction.Birds])
		{
			combatant.RefreshHealth();
			battle.m_SumOfInitalHealth += (int)combatant.BaseHealth;
		}
		PlaceRageChili();
		DIContainerLogic.GetBattleService().ReCalculateInitiative(battle);
		yield return m_Battle.StartCoroutine(m_Battle.PlaceCharacter(m_Battle.m_BirdCenterPosition, Faction.Birds));
		yield return m_Battle.StartCoroutine(m_Battle.PlaceCharacter(m_Battle.m_PigCenterPosition, Faction.Pigs));
		SpreadFormation(Faction.Birds);
		SpreadFormation(Faction.Pigs);
		// The teams wait off screen while their cards are shown; long weapons would reach into view, so they're hidden.
		var waiting = battle.m_CombatantsByInitiative.Where(c => c.CombatantView != null).Select(c => c.CombatantView).ToList();
		foreach (var view in waiting)
		{
			view.gameObject.SetActive(false);
		}
		for (var i = 0; i < playerTeam.Count; i++)
		{
			playerTeam[i].SetOrder(m_NextOrder++);
			Run(playerTeam[i].MoveTo(SlotPosition(playerPigs[i]), FormationScale, 0f, 0.5f, i * 0.1f));
		}
		for (var i = 0; i < enemyTeam.Count; i++)
		{
			var card = enemyTeam[i];
			card.SetOrder(m_NextOrder++);
			Run(card.MoveTo(SlotPosition(enemyPigs[i]), FormationScale, 0f, 0.5f, 0.15f + i * 0.1f));
			if (!card.FaceUp)
			{
				Run(card.Flip(true, 0.3f, 0.35f + i * 0.1f));
			}
		}
		LayoutDeck(Faction.Pigs);
		yield return StartCoroutine(WaitForAnimations());
		yield return StartCoroutine(Wait(1.1f));
		for (var i = 0; i < playerTeam.Count; i++)
		{
			Run(LeaveAndDestroy(playerTeam[i], -1f, i * 0.12f));
		}
		for (var i = 0; i < enemyTeam.Count; i++)
		{
			Run(LeaveAndDestroy(enemyTeam[i], 1f, i * 0.12f));
		}
		yield return StartCoroutine(WaitForAnimations());
		foreach (var view in waiting)
		{
			if (view != null)
			{
				view.gameObject.SetActive(true);
			}
		}
		// Let the rigs settle (they start on Idle) before they walk in.
		yield return null;
		yield return null;
		// As SetupInitialPositions does after placing.
		var summedEnterDelay = (float)battle.m_CombatantsByInitiative.Count * DIContainerLogic.GetPacingBalancing().PerCombatantEnterDelay + DIContainerLogic.GetPacingBalancing().BaseBattleEnterDelay;
		m_Battle.StartCoroutine(m_Battle.EnterBirds());
		m_Battle.StartCoroutine(m_Battle.EnterPigs());
		yield return new WaitForSeconds(summedEnterDelay);
		m_Battle.SpawnHealthBars();
		yield return new WaitForSeconds(Mathf.Max(0f, DIContainerLogic.GetPacingBalancing().AfterEnterBattleGroundDelay - summedEnterDelay));
	}

	// The arena layout packs a team tightly: spread each team's spots out from their middle, and move the whole team
	// away from the battleground's centre. Replacements and summons take their spots from these.
	private void SpreadFormation(Faction faction)
	{
		var views = m_Battle.Model.m_CombatantsPerFaction[faction].Where(c => c.CombatantView != null).Select(c => c.CombatantView).ToList();
		if (views.Count == 0)
		{
			return;
		}
		var middle = Vector3.zero;
		foreach (var view in views)
		{
			middle += view.CachedUnfocusedPos;
		}
		middle /= views.Count;
		var outward = faction == Faction.Birds ? -1f : 1f;
		foreach (var view in views)
		{
			var old = view.CachedUnfocusedPos;
			var spot = middle + Vector3.Scale(old - middle, new Vector3(FormationSpreadX, 1f, FormationSpreadDepth)) + new Vector3(outward * FormationPushOut, 0f, 0f);
			view.CachedUnfocusedPos = spot;
			view.m_StartPositionY = spot.z;
			// The view waits off screen by its start offset: it moves along with its spot.
			view.transform.position += spot - old;
		}
	}

	private List<ICombatant> AddPigs(Faction faction, List<BaconDraftCard> cards)
	{
		var battle = m_Battle.Model;
		var list = battle.m_CombatantsPerFaction[faction];
		// Biggest to smallest from top to bottom: the PvP layout puts combatants 0, 1, 2 at the top, middle and bottom.
		// The cards are reordered too, so card i still goes to pig i's spot.
		var ordered = cards.OrderByDescending(c => BaconDraft.SizeRank(c.NameId)).ToList();
		cards.Clear();
		cards.AddRange(ordered);
		var pigs = new List<ICombatant>();
		foreach (var card in cards)
		{
			pigs.Add(CreatePig(card.NameId, faction));
		}
		// The hero ally keeps the back row (the PvP layout puts the fourth combatant there).
		list.InsertRange(0, pigs);
		return pigs;
	}

	private BaconDraftPigCombatant CreatePig(string nameId, Faction faction)
	{
		var pig = new BaconDraftPigCombatant(BaconDraft.CreatePigModel(nameId, m_Battle.Model), faction, nameId);
		pig.KnockOutOnDefeat = false;
		pig.Defeated += delegate
		{
			OnPigDefeated(pig);
		};
		return pig;
	}

	// The middle of a pig's spot on screen, in this director's units.
	private Vector2 SlotPosition(ICombatant combatant)
	{
		var view = combatant.CombatantView;
		if (view == null)
		{
			return Vector2.zero;
		}
		var center = combatant.CombatantFaction == Faction.Birds ? m_Battle.m_BirdCenterPosition : m_Battle.m_PigCenterPosition;
		var bodyOffset = view.m_AssetController != null && view.m_AssetController.BodyCenter != null ? view.m_AssetController.BodyCenter.position - view.transform.position : new Vector3(0f, 60f, 0f);
		return WorldToLocal(center.position + view.CachedUnfocusedPos + bodyOffset);
	}

	private Vector2 WorldToLocal(Vector3 world)
	{
		var camera = m_Battle.m_SceneryCamera;
		var screen = camera != null ? camera.WorldToScreenPoint(world) : new Vector3(Screen.width / 2f, Screen.height / 2f, 0f);
		return ScreenToLocal(screen);
	}

	private Vector2 ScreenToLocal(Vector3 screen)
	{
		return new Vector2((screen.x / Screen.width - 0.5f) * Width, (screen.y / Screen.height - 0.5f) * Height);
	}

	// ---------------------------------------------------------------- replacements

	private readonly Dictionary<Faction, HashSet<ICombatant>> m_DefeatedCardPigs = new Dictionary<Faction, HashSet<ICombatant>>();

	// A side's drafted pigs defeated so far (not summons). Incompetent Minions counts them (ModifyDamageByDefeatedPigs).
	public HashSet<ICombatant> DefeatedCardPigs(Faction faction)
	{
		HashSet<ICombatant> set;
		if (!m_DefeatedCardPigs.TryGetValue(faction, out set))
		{
			set = new HashSet<ICombatant>();
			m_DefeatedCardPigs[faction] = set;
		}
		return set;
	}

	private void OnPigDefeated(BaconDraftPigCombatant pig)
	{
		// A summon's spot isn't the formation's: nothing replaces it.
		if (pig.IsSummon)
		{
			StartCoroutine(RemoveWhenGone(pig));
			return;
		}
		var view = pig.CombatantView;
		var slot = new FallenSlot
		{
			Dead = pig,
			Initiative = pig.CurrentInitiative
		};
		if (view != null)
		{
			slot.CachedPos = view.CachedUnfocusedPos;
			slot.Row = view.m_PlacedRow;
			slot.StartY = view.m_StartPositionY;
			slot.BodyOffset = view.m_AssetController != null && view.m_AssetController.BodyCenter != null ? view.m_AssetController.BodyCenter.position - view.transform.position : new Vector3(0f, 60f, 0f);
		}
		m_Fallen[pig.CombatantFaction].Add(slot);
		DefeatedCardPigs(pig.CombatantFaction).Add(pig);
		StartCoroutine(RemoveWhenGone(pig));
	}

	// Battle code walks the side lists and uses each one's view; a fallen pig's view is destroyed after its defeat
	// animation, so it leaves its side's list then (not right away: the defeat happens inside skills walking the lists).
	private IEnumerator RemoveWhenGone(BaconDraftPigCombatant pig)
	{
		var end = Time.unscaledTime + 8f;
		while (pig.CombatantView != null && Time.unscaledTime < end)
		{
			yield return null;
		}
		List<ICombatant> list;
		if (!pig.IsAlive && m_Battle != null && m_Battle.Model.m_CombatantsPerFaction.TryGetValue(pig.CombatantFaction, out list))
		{
			list.Remove(pig);
		}
	}

	// At the start of a side's turn its fallen pigs are replaced from its deck, all in one draw. The player picks the
	// cards; the opponent's come from its deck (and turn face up on the way).
	public IEnumerator ReplaceFallen(Faction faction)
	{
		return ReplaceFallen(faction, true);
	}

	// joinThisTurn: the new pigs act in the turn running now (at a side's turn start), else from the next round.
	public IEnumerator ReplaceFallen(Faction faction, bool joinThisTurn)
	{
		var fallen = m_Fallen[faction];
		if (fallen.Count == 0 || m_Battle.IsBattleEnded())
		{
			yield break;
		}
		var deck = faction == Faction.Birds ? m_PlayerDeck : m_EnemyDeck;
		var slots = fallen.Take(deck.Count).ToList();
		// Spots the deck can't fill any more stay empty.
		fallen.Clear();
		if (slots.Count == 0)
		{
			yield break;
		}
		var chosen = new List<BaconDraftCard>();
		if (faction == Faction.Birds)
		{
			yield return StartCoroutine(PlayerChooses(slots, chosen));
		}
		else
		{
			// The biggest of its picks takes the top spot when that one is free.
			var picks = m_EnemyDeck.OrderByDescending(c => BaconDraft.CardValue(c.NameId)).Take(slots.Count).OrderByDescending(c => BaconDraft.SizeRank(c.NameId)).ToList();
			slots = MatchBySize(faction, slots, picks);
			// The opponent thinks it over before it plays its cards.
			ShowPrompt("OpponentPicking");
			yield return StartCoroutine(Wait(0.9f + (float)m_Random.NextDouble() * 1.3f));
			ShowPrompt(null);
			foreach (var slot in slots)
			{
				var card = picks[slots.IndexOf(slot)];
				m_EnemyDeck.Remove(card);
				m_InFlight[faction]++;
				chosen.Add(card);
				card.SetOrder(m_NextOrder++);
				Run(card.MoveTo(SlotCardPosition(faction, slot), FormationScale, 0f, 0.5f, 0f));
				if (!card.FaceUp)
				{
					Run(card.Flip(true, 0.3f, 0.3f));
				}
				yield return StartCoroutine(Wait(0.45f + (float)m_Random.NextDouble() * 0.5f));
			}
			LayoutDeck(Faction.Pigs);
			yield return StartCoroutine(WaitForAnimations());
		}
		yield return StartCoroutine(Wait(0.6f));
		var entering = 0;
		for (var i = 0; i < slots.Count; i++)
		{
			entering++;
			StartCoroutine(ReplaceInSlot(faction, slots[i], chosen[i], i * 0.15f, joinThisTurn, () => entering--));
		}
		while (entering > 0)
		{
			yield return null;
		}
	}

	// Orders slots so slots[i] suits picks[i] (picks sorted biggest first): the highest open spot on screen gets the
	// biggest pig, and so on down, as in the starting formation.
	private List<FallenSlot> MatchBySize(Faction faction, List<FallenSlot> slots, List<BaconDraftCard> picks)
	{
		return slots.OrderByDescending(slot => SlotCardPosition(faction, slot).y).Take(picks.Count).ToList();
	}

	private Vector2 SlotCardPosition(Faction faction, FallenSlot slot)
	{
		var center = faction == Faction.Birds ? m_Battle.m_BirdCenterPosition : m_Battle.m_PigCenterPosition;
		return WorldToLocal(center.position + slot.CachedPos + slot.BodyOffset);
	}

	private IEnumerator PlayerChooses(List<FallenSlot> slots, List<BaconDraftCard> chosen)
	{
		var cards = m_PlayerDeck.ToList();
		var spacing = Mathf.Min(230f, (Width - 260f) / Mathf.Max(1, cards.Count));
		for (var i = 0; i < cards.Count; i++)
		{
			cards[i].SetOrder(m_NextOrder++);
			Run(cards[i].MoveTo(new Vector2((i - (cards.Count - 1) / 2f) * spacing, -40f), ChoiceScale, 0f, 0.4f, i * 0.04f));
			if (!cards[i].FaceUp)
			{
				Run(cards[i].Flip(true, 0.25f));
			}
		}
		yield return StartCoroutine(WaitForAnimations());
		ShowPrompt("PickReplacement", 330f);
		// Each pick goes to the next open spot as it's tapped; once all are picked they're matched by size (below).
		var free = slots.OrderByDescending(slot => SlotCardPosition(Faction.Birds, slot).y).ToList();
		var assigned = new List<FallenSlot>();
		while (free.Count > 0)
		{
			BaconDraftCard picked = null;
			ShowPrompt(cards.Count - chosen.Count == 1 ? "LastCard" : "PickReplacement", 330f);
			m_OnTap = card =>
			{
				if (picked == null && cards.Contains(card) && !chosen.Contains(card))
				{
					picked = card;
				}
			};
			while (picked == null)
			{
				yield return null;
			}
			m_OnTap = null;
			var slot = free[0];
			free.Remove(slot);
			assigned.Add(slot);
			chosen.Add(picked);
			m_PlayerDeck.Remove(picked);
			m_InFlight[Faction.Birds]++;
			picked.PlayCheer();
			picked.SetOrder(m_NextOrder++);
			Run(picked.MoveTo(SlotCardPosition(Faction.Birds, slot), FormationScale, 0f, 0.45f, 0f));
		}
		// Biggest to smallest from top to bottom: re-match the picks to the spots, and move any card that changes spot.
		var bySize = chosen.OrderByDescending(c => BaconDraft.SizeRank(c.NameId)).ToList();
		var matched = MatchBySize(Faction.Birds, assigned, bySize);
		for (var i = 0; i < bySize.Count; i++)
		{
			if (assigned.IndexOf(matched[i]) != chosen.IndexOf(bySize[i]))
			{
				Run(bySize[i].MoveTo(SlotCardPosition(Faction.Birds, matched[i]), FormationScale, 0f, 0.35f, 0.1f));
			}
		}
		// slots[i] is where chosen[i] goes.
		chosen.Clear();
		chosen.AddRange(bySize);
		slots.Clear();
		slots.AddRange(matched);
		ShowPrompt(null);
		LayoutDeck(Faction.Birds);
		yield return StartCoroutine(WaitForAnimations());
	}

	private IEnumerator ReplaceInSlot(Faction faction, FallenSlot slot, BaconDraftCard card, float delay, bool joinThisTurn, Action done)
	{
		var landed = false;
		yield return StartCoroutine(Wait(delay));
		// The card leaves to its side; its pig comes back from there.
		yield return StartCoroutine(LeaveAndDestroy(card, faction == Faction.Birds ? -1f : 1f, 0f));
		try
		{
			var battle = m_Battle.Model;
			if (!m_Battle.IsBattleEnded())
			{
				var pig = CreatePig(card.NameId, faction);
				pig.CurrentInitiative = slot.Initiative;
				var list = battle.m_CombatantsPerFaction[faction];
				var index = list.IndexOf(slot.Dead);
				if (index >= 0)
				{
					list[index] = pig;
				}
				else
				{
					list.Insert(Mathf.Max(0, list.Count - 1), pig);
				}
				landed = true;
				m_InFlight[faction]--;
				var view = CreateView(pig, faction, slot.CachedPos, slot.Row, slot.StartY);
				view.m_InitialStartPosOffset = new Vector3((faction != Faction.Birds ? 1f : -1f) * m_Battle.m_StartPosOffset, 0f, 0f);
				view.transform.localPosition += view.m_InitialStartPosOffset;
				DIContainerLogic.GetBattleService().ReCalculateInitiative(battle);
				// It acts this turn: the birds' turn counts the not-acted list from its front, the pigs act from it in order.
				if (joinThisTurn && !battle.m_CombatantsNotActed.Contains(pig))
				{
					if (faction == Faction.Birds)
					{
						battle.m_CombatantsNotActed.Insert(0, pig);
					}
					else
					{
						battle.m_CombatantsNotActed.Add(pig);
					}
				}
				// The rig starts on Idle in its first frames; walking in before that would slide it in standing.
				yield return null;
				yield return null;
				var walk = view.PlayGoToBasePositionFromStartPosition();
				m_Battle.StartCoroutine(FinishEntering(pig, view, Mathf.Min(walk, 1.5f)));
				yield return new WaitForSeconds(Mathf.Min(walk, 1.5f));
			}
		}
		finally
		{
			if (!landed)
			{
				m_InFlight[faction]--;
			}
			done();
		}
	}

	// A battle view for a pig that joins mid-battle, standing on spot (relative to its side's centre).
	private CharacterControllerBattleGroundBase CreateView(ICombatant pig, Faction faction, Vector3 spot, int row, float startY)
	{
		var center = faction == Faction.Birds ? m_Battle.m_BirdCenterPosition : m_Battle.m_PigCenterPosition;
		var view = UnityEngine.Object.Instantiate(m_Battle.m_CharacterControllerBattlegroundPrefab, center.position + spot, Quaternion.identity) as CharacterControllerBattleGroundBase;
		view.transform.parent = m_Battle.m_BattleArea;
		view.SetModel(pig, m_Battle);
		UnityHelper.SetLayerRecusively(view.gameObject, LayerMask.NameToLayer("Scenery"));
		view.CachedUnfocusedPos = spot;
		view.m_PlacedRow = row;
		view.m_StartPositionY = startY;
		view.gameObject.SetActive(true);
		return view;
	}

	// Bacon Draft summons (a Banshee's Cry for Help): they join the summoner's side, appear in a puff in front of it,
	// and act from the next round. They aren't cards: they don't count for the win and aren't replaced.
	public IEnumerator Summon(ICombatant source, BattleParticipantTableBalancingData table, int amount)
	{
		var battle = m_Battle.Model;
		var faction = source.CombatantFaction;
		var ids = table != null && table.BattleParticipants != null ? table.BattleParticipants.Select(e => e.NameId).Where(BaconDraft.IsKnownPig).ToList() : new List<string>();
		var standing = battle.m_CombatantsByInitiative.Count(c => c.CombatantFaction == faction);
		var count = Mathf.Min(amount, Mathf.Max(0, MaxPerSide - standing));
		var sourceView = source.CombatantView;
		if (ids.Count == 0 || count <= 0 || sourceView == null)
		{
			if (sourceView != null && sourceView.m_AssetController != null)
			{
				sourceView.m_AssetController.PlayMournAnim();
				yield return new WaitForSeconds(sourceView.m_AssetController.GetMournAnimationLength());
			}
			yield break;
		}
		var list = battle.m_CombatantsPerFaction[faction];
		var forward = faction == Faction.Birds ? 1f : -1f;
		VisualEffectSetting puff;
		DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting("PigDefeated_Small", out puff);
		for (var i = 0; i < count; i++)
		{
			var nameId = ids[m_Random.Next(ids.Count)];
			var pig = new BaconDraftPigCombatant(BaconDraft.CreatePigModel(nameId, battle), faction, nameId) { IsSummon = true };
			pig.KnockOutOnDefeat = false;
			var summoned = pig;
			pig.Defeated += delegate
			{
				OnPigDefeated(summoned);
			};
			pig.summoningType = SummoningType.Summoned;
			pig.HasUsageDelay = true;
			pig.CurrentInitiative = source.CurrentInitiative + 1;
			// Before the hero ally, who keeps the end of the list.
			list.Insert(Mathf.Max(0, list.Count - 1), pig);
			var spot = sourceView.CachedUnfocusedPos + new Vector3(forward * (120f + 80f * i), 0f, -60f - 40f * i);
			var view = CreateView(pig, faction, spot, sourceView.m_PlacedRow, spot.z);
			if (puff != null)
			{
				m_Battle.StartCoroutine(m_Battle.InstantiateEffects(pig, puff.VisualEffects[0], puff, new List<ICombatant> { pig }, false));
			}
			pig.Entered = true;
			view.SpawnHealthBar();
			foreach (var skill in pig.GetSkills())
			{
				if (skill != null && skill.Model.Balancing.TargetType == SkillTargetTypes.Passive)
				{
					skill.DoActionInstant(battle, pig, pig);
				}
			}
			yield return new WaitForSeconds(0.2f);
		}
		DIContainerLogic.GetBattleService().ReCalculateInitiative(battle);
	}

	private IEnumerator FinishEntering(BaconDraftPigCombatant pig, CharacterControllerBattleGroundBase view, float walk)
	{
		yield return new WaitForSeconds(walk);
		pig.Entered = true;
		if (view != null)
		{
			view.SpawnHealthBar();
		}
		foreach (var skill in pig.GetSkills())
		{
			if (skill != null && skill.Model.Balancing.TargetType == SkillTargetTypes.Passive)
			{
				skill.DoActionInstant(m_Battle.Model, pig, pig);
			}
		}
	}

	// ---------------------------------------------------------------- card pigs left, moves per turn

	// A side's card pigs: standing on the field, waiting in its deck, or on their way from the deck.
	public int CardsLeft(Faction faction)
	{
		List<ICombatant> list;
		var standing = m_Battle.Model.m_CombatantsPerFaction.TryGetValue(faction, out list) ? list.Count(IsCardPigInPlay) : 0;
		var deck = faction == Faction.Birds ? m_PlayerDeck.Count : m_EnemyDeck.Count;
		return standing + deck + m_InFlight[faction];
	}

	// A pig still standing on a side, drafted or summoned. One knocked out (an undead waiting to revive) doesn't
	// count, so a side whose pigs are all down loses.
	private static bool IsCardPigInPlay(ICombatant combatant)
	{
		var pig = combatant as BaconDraftPigCombatant;
		return pig != null && pig.IsAlive && !pig.IsKnockedOut;
	}

	// A side with nobody standing (its hero ally down too) never gets a turn of its own, so its fallen pigs are
	// replaced right away; they act from the next round.
	public IEnumerator ReplaceIfWipedOut()
	{
		if (!TeamsReady || m_Battle.IsBattleEnded())
		{
			yield break;
		}
		foreach (var faction in new[] { Faction.Birds, Faction.Pigs })
		{
			var deck = faction == Faction.Birds ? m_PlayerDeck : m_EnemyDeck;
			if (m_Fallen[faction].Count > 0 && deck.Count > 0 && !m_Battle.Model.m_CombatantsByInitiative.Any(c => c.CombatantFaction == faction))
			{
				yield return StartCoroutine(ReplaceFallen(faction, false));
			}
		}
	}

	// The start of a side's turn: the player gets MovesPerTurn moves; the opponent picks which of its combatants act.
	public void BeginTurn(Faction faction)
	{
		var battle = m_Battle.Model;
		if (faction == Faction.Birds)
		{
			m_PlayerMoves.Clear();
			m_PlayerMovesOpen = true;
			ShowMovesLeft(BaconDraft.MovesPerTurn);
			return;
		}
		ShowMovesLeft(0);
		m_PlayerMovesOpen = false;
		var waiting = battle.m_CombatantsNotActed.Where(c => c.CombatantFaction == Faction.Pigs && c.IsParticipating).ToList();
		if (waiting.Count <= BaconDraft.MovesPerTurn)
		{
			return;
		}
		// Charging combatants first (their charge only moves on when they act), then the hardest hitters; stunned
		// ones would waste a move, and so would melee-only ones facing only Pie in the Sky foes.
		var actors = waiting.OrderBy(c => c.IsStunned ? 1 : 0).ThenBy(c => HasNoUsefulMove(battle, c) ? 1 : 0).ThenByDescending(c => c.IsCharging ? 1 : 0).ThenByDescending(c => c.ModifiedAttack * (0.85f + (float)m_Random.NextDouble() * 0.3f)).Take(BaconDraft.MovesPerTurn).ToList();
		foreach (var combatant in waiting)
		{
			if (!actors.Contains(combatant))
			{
				combatant.ActedThisTurn = true;
				battle.m_CombatantsNotActed.Remove(combatant);
			}
		}
	}

	// Every attack would be a melee swing at a melee-immune foe (ImmunityToMelee) and there is no support skill.
	private static bool HasNoUsefulMove(BattleGameData battle, ICombatant combatant)
	{
		if (combatant.IsCharging)
		{
			return false;
		}
		var moves = combatant.GetSkills().Where(s => s != null && !s.m_IsRageSkill).ToList();
		if (moves.Any(s => s.Model.Balancing.TargetType == SkillTargetTypes.Support || s.Model.Balancing.TargetType == SkillTargetTypes.Combo))
		{
			return false;
		}
		var attacks = moves.Where(s => s.Model.Balancing.TargetType == SkillTargetTypes.Attack).ToList();
		return attacks.Count > 0 && attacks.All(s => ImmunityToMelee.IsWastedOnAll(battle, combatant, s));
	}

	// A player's combatant took its move (the move is given; it may still be playing out). With the last move
	// given, the others' turns end.
	public void OnMoveCommitted(ICombatant combatant)
	{
		if (!m_PlayerMovesOpen || combatant == null || combatant.CombatantFaction != Faction.Birds || m_PlayerMoves.Contains(combatant))
		{
			return;
		}
		m_PlayerMoves.Add(combatant);
		var left = BaconDraft.MovesPerTurn - m_PlayerMoves.Count;
		ShowMovesLeft(left);
		if (left > 0)
		{
			return;
		}
		m_PlayerMovesOpen = false;
		foreach (var other in m_Battle.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds && !m_PlayerMoves.Contains(c)).ToList())
		{
			other.ActedThisTurn = true;
			if (other.StartedHisTurn)
			{
				other.StartedHisTurn = false;
				var view = other.CombatantView as CharacterControllerBattleGround;
				if (view != null)
				{
					view.EndTurnWithoutMove();
				}
			}
		}
	}

	private void ShowMovesLeft(int left)
	{
		if (m_MovesLabel == null)
		{
			return;
		}
		var texture = left > 0 ? Resources.Load<Texture2D>("BaconDraft/Prompt_Moves" + left) : null;
		if (texture == null)
		{
			m_MovesLabel.gameObject.SetActive(false);
			return;
		}
		var labelHeight = texture.height * 0.55f;
		m_MovesLabel.SetTexture(texture, texture.width * 0.55f, labelHeight);
		// Just above the rage chili (which sits above the player's deck).
		var chili = ChiliCentre();
		m_MovesLabel.transform.localPosition = new Vector3(chili.x, chili.y + ChiliHalfHeight() + 10f + labelHeight / 2f, -2000f);
		m_MovesLabel.gameObject.SetActive(true);
	}

	// A hero ally knocked out gets back up like an arena bird: its knock-out revive (a 3-step charge that started
	// when it fell) moves on at the start of each of its side's turns, so it stands again after 2 turns, and acts in
	// the turn it gets up.
	public IEnumerator ReviveTick(Faction faction)
	{
		var battle = m_Battle.Model;
		List<ICombatant> list;
		if (!TeamsReady || !battle.m_CombatantsPerFaction.TryGetValue(faction, out list))
		{
			yield break;
		}
		// Hero allies (the arena revive) and undead pigs (their own revive).
		foreach (var hero in list.Where(c => (BaconDraft.IsHero(battle, c) || c is BaconDraftPigCombatant) && c.IsKnockedOut && c.KnockedOutSkill != null && c.CombatantView != null).ToList())
		{
			DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.OnCharge, hero, hero);
			hero.RaiseTurnStarted(battle.m_CurrentTurn);
			var skill = hero.KnockedOutSkill;
			var bones = hero.CombatantView.m_AssetController != null ? hero.CombatantView.m_AssetController.m_BoneAnimation : null;
			if (bones != null)
			{
				bones.UnregisterUserTriggerDelegate(skill.BoneAnimationUserTrigger);
				bones.RegisterUserTriggerDelegate(skill.BoneAnimationUserTrigger);
			}
			hero.AttackTarget = hero;
			yield return m_Battle.StartCoroutine(skill.DoAction(battle, hero, hero));
			hero.IsAttacking = false;
			if (bones != null)
			{
				bones.UnregisterUserTriggerDelegate(skill.BoneAnimationUserTrigger);
			}
			if (hero.IsKnockedOut || !hero.IsAlive)
			{
				continue;
			}
			DIContainerLogic.GetBattleService().ReCalculateInitiative(battle);
			hero.ActedThisTurn = false;
			if (!battle.m_CombatantsNotActed.Contains(hero))
			{
				if (faction == Faction.Birds)
				{
					battle.m_CombatantsNotActed.Insert(0, hero);
				}
				else
				{
					battle.m_CombatantsNotActed.Add(hero);
				}
			}
		}
	}

	// How far above the deck's top the chili's middle sits (director units).
	private const float ChiliAboveDeck = 120f;

	// Where the rage chili's middle goes (director units): above the middle of the deck's three cards, clear of their tops.
	private Vector2 ChiliCentre()
	{
		var spacing = CardWidth * DeckScale * 0.58f;
		var deckMiddle = 0f - Width / 2f + DeckMargin + CardWidth * DeckScale / 2f + spacing;
		var deckTop = 0f - Height / 2f + CardHeight * DeckScale * DeckPeek;
		return new Vector2(deckMiddle, deckTop + ChiliAboveDeck);
	}

	// Half the rage chili's on-screen height in director units (measured from its widgets; a guess when it can't be).
	private float ChiliHalfHeight()
	{
		var ui = m_Battle.m_BattleUI;
		var interfaceCamera = m_Battle.m_InterfaceCamera;
		if (ui == null || ui.m_RageMeter == null || interfaceCamera == null || Screen.height <= 0)
		{
			return 75f;
		}
		var bounds = NGUIMath.CalculateAbsoluteWidgetBounds(ui.m_RageMeter.transform);
		var top = interfaceCamera.WorldToScreenPoint(bounds.max).y;
		var bottom = interfaceCamera.WorldToScreenPoint(bounds.min).y;
		var half = Mathf.Abs(top - bottom) / 2f / (Screen.height / Height);
		return half > 1f ? Mathf.Clamp(half, 40f, 160f) : 75f;
	}

	// The rage chili sits above the player's deck in the bottom left corner (as laid out for its three cards).
	private void PlaceRageChili()
	{
		var ui = m_Battle.m_BattleUI;
		var interfaceCamera = m_Battle.m_InterfaceCamera;
		if (ui == null || ui.m_RageMeter == null || interfaceCamera == null)
		{
			return;
		}
		var layout = ui.m_RageMeter.GetComponent<LayoutControl>();
		if (layout == null || layout.m_LayoutSet == null)
		{
			return;
		}
		var chili = ChiliCentre();
		var pixels = Screen.height / Height;
		var anchor = interfaceCamera.ScreenToWorldPoint(new Vector3(Screen.width / 2f, 0f, 0f));
		var target = interfaceCamera.ScreenToWorldPoint(new Vector3(Screen.width / 2f + chili.x * pixels, Screen.height / 2f + chili.y * pixels, 0f));
		var position = layout.m_LayoutSet.m_v3Position;
		position.x = target.x - anchor.x;
		position.y = target.y - anchor.y;
		layout.m_LayoutSet.m_v3Position = position;
	}

	// ---------------------------------------------------------------- the end

	public IEnumerator RunEnding(Faction winner)
	{
		if (m_Root == null)
		{
			yield break;
		}
		ShowPrompt(null);
		ShowMovesLeft(0);
		m_PlayerMovesOpen = false;
		m_OnTap = null;
		HideDescription();
		// Every card turns face up; the decks come further in to show it.
		foreach (var card in m_PlayerDeck.Concat(m_EnemyDeck))
		{
			if (!card.FaceUp)
			{
				Run(card.Flip(true, 0.3f));
			}
		}
		LayoutDeck(Faction.Birds, 0.75f);
		LayoutDeck(Faction.Pigs, 0.75f);
		yield return StartCoroutine(WaitForAnimations());
		foreach (var card in m_PlayerDeck)
		{
			card.React(winner == Faction.Birds);
		}
		foreach (var card in m_EnemyDeck)
		{
			card.React(winner == Faction.Pigs);
		}
		foreach (var combatant in m_Battle.Model.m_CombatantsByInitiative.ToList())
		{
			if (combatant.CombatantView == null || !combatant.IsAlive || combatant.IsKnockedOut)
			{
				continue;
			}
			if (combatant.CombatantFaction == winner)
			{
				combatant.CombatantView.PlayCheerCharacter();
			}
			else
			{
				combatant.CombatantView.PlayMournAnimation();
			}
		}
		yield return StartCoroutine(Wait(1.4f));
		// The cards leave while the battle moves on to its result.
		foreach (var card in m_PlayerDeck.ToList())
		{
			Run(LeaveAndDestroy(card, 0f, 0f, -1f));
		}
		foreach (var card in m_EnemyDeck.ToList())
		{
			Run(LeaveAndDestroy(card, 0f, 0f, 1f));
		}
	}

	// ---------------------------------------------------------------- cards and decks

	private BaconDraftCard CreateCard(string nameId, Faction owner, bool faceUp, Vector2 position, float scale)
	{
		var card = BaconDraftCard.Create(this, m_Root, nameId, BaconDraft.CreatePigModel(nameId, m_Battle.Model), faceUp);
		card.Owner = owner;
		card.SetOrder(m_NextOrder++);
		card.Place(position, scale, 0f);
		m_AllCards.Add(card);
		return card;
	}

	private void AddToDeck(BaconDraftCard card, Faction owner, bool turnFaceUp = false)
	{
		m_PlayerDeck.Remove(card);
		m_EnemyDeck.Remove(card);
		card.Owner = owner;
		(owner == Faction.Birds ? m_PlayerDeck : m_EnemyDeck).Add(card);
		if (turnFaceUp && !card.FaceUp)
		{
			Run(card.Flip(true, 0.25f, 0.15f));
		}
		LayoutDeck(owner);
	}

	// The player's deck sits at the bottom middle (the rage chili is to its left), the opponent's at the top edge
	// above its team, turned toward the opponent. peek: how much of the cards shows.
	private void LayoutDeck(Faction owner, float peek = DeckPeek)
	{
		var deck = owner == Faction.Birds ? m_PlayerDeck : m_EnemyDeck;
		var count = deck.Count;
		var cardHeight = CardHeight * DeckScale;
		var spacing = CardWidth * DeckScale * 0.58f;
		// The player's deck in the bottom left corner (the rage chili above it), the opponent's in the top right.
		var corner = Width / 2f - DeckMargin - CardWidth * DeckScale / 2f;
		for (var i = 0; i < count; i++)
		{
			var offset = i - (count - 1) / 2f;
			var fan = offset * 4f;
			var drop = Mathf.Abs(offset) * 7f;
			Vector2 position;
			float angle;
			if (owner == Faction.Birds)
			{
				position = new Vector2(0f - corner + i * spacing, -Height / 2f + cardHeight * (peek - 0.5f) - drop);
				angle = -fan;
			}
			else
			{
				position = new Vector2(corner - i * spacing, Height / 2f - cardHeight * (peek - 0.5f) + drop);
				angle = 180f + fan;
			}
			deck[i].SetOrder(m_NextOrder++);
			Run(deck[i].MoveTo(position, DeckScale, angle, 0.4f, 0f));
		}
	}

	// Off the screen to one side (dir -1 left, 1 right) or, with vertical set, off the bottom (-1) or top (1).
	private IEnumerator LeaveAndDestroy(BaconDraftCard card, float dir, float delay, float vertical = 0f)
	{
		yield return StartCoroutine(Wait(delay));
		var target = vertical != 0f ? new Vector2(card.Position.x, vertical * (Height / 2f + 300f)) : new Vector2(dir * (Width / 2f + 260f), card.Position.y);
		yield return StartCoroutine(card.MoveTo(target, card.Scale, card.Angle, 0.45f, 0f, EaseIn));
		m_AllCards.Remove(card);
		m_PlayerDeck.Remove(card);
		m_EnemyDeck.Remove(card);
		card.Destroy();
	}

	// ---------------------------------------------------------------- prompts and input

	private void ShowPrompt(string key, float y = 300f)
	{
		if (m_Prompt == null)
		{
			return;
		}
		if (string.IsNullOrEmpty(key))
		{
			m_Prompt.gameObject.SetActive(false);
			return;
		}
		var texture = Resources.Load<Texture2D>("BaconDraft/Prompt_" + key);
		if (texture == null)
		{
			m_Prompt.gameObject.SetActive(false);
			return;
		}
		m_Prompt.SetTexture(texture, texture.width * 0.8f, texture.height * 0.8f);
		m_Prompt.transform.localPosition = new Vector3(0f, y, -2000f);
		m_Prompt.gameObject.SetActive(true);
		StartCoroutine(Fade(m_Prompt, 0f, 1f, 0.2f));
	}

	private void Update()
	{
		if (m_Camera == null)
		{
			return;
		}
		if (Input.GetMouseButtonDown(0))
		{
			var card = CardAt(Input.mousePosition);
			if (card != null && card.FaceUp)
			{
				m_Pressed = card;
				m_PressTime = Time.unscaledTime;
				m_PressPosition = Input.mousePosition;
				m_HoldShown = false;
			}
		}
		if (m_Pressed == null)
		{
			return;
		}
		if (Input.GetMouseButton(0))
		{
			if (!m_HoldShown && Time.unscaledTime - m_PressTime >= HoldTime && (Input.mousePosition - m_PressPosition).magnitude < TapSlop)
			{
				m_HoldShown = true;
				ShowDescription(m_Pressed);
			}
			return;
		}
		var pressed = m_Pressed;
		m_Pressed = null;
		if (m_HoldShown)
		{
			HideDescription();
			return;
		}
		if ((Input.mousePosition - m_PressPosition).magnitude < TapSlop && CardAt(Input.mousePosition) == pressed && m_OnTap != null)
		{
			m_OnTap(pressed);
		}
	}

	private BaconDraftCard CardAt(Vector3 screen)
	{
		RaycastHit hit;
		if (!Physics.Raycast(m_Camera.ScreenPointToRay(screen), out hit, 20000f, 1 << Layer))
		{
			return null;
		}
		return hit.collider != null ? hit.collider.GetComponent<BaconDraftCard>() : null;
	}

	// Tap and hold: the pig's info overlay, as for a pig in battle.
	private void ShowDescription(BaconDraftCard card)
	{
		var scenery = m_Battle.m_SceneryCamera;
		if (scenery == null || card.Model == null)
		{
			return;
		}
		if (m_OverlayAnchor == null)
		{
			m_OverlayAnchor = new GameObject("BaconDraftOverlayAnchor").transform;
			m_OverlayAnchor.parent = m_Battle.m_BattleArea;
		}
		var screen = m_Camera.WorldToScreenPoint(card.transform.position + new Vector3(0f, CardHeight * card.Scale * 0.25f, 0f));
		var depth = scenery.WorldToScreenPoint(m_Battle.m_BattleArea.position).z;
		m_OverlayAnchor.position = scenery.ScreenToWorldPoint(new Vector3(screen.x, screen.y, depth));
		var combatant = new PigCombatant(card.Model);
		combatant.RefreshHealth();
		DIContainerInfrastructure.GetCoreStateMgr().m_InfoOverlays.ShowCharacterOverlay(m_OverlayAnchor, combatant, false, false);
	}

	private void HideDescription()
	{
		if (m_OverlayAnchor != null)
		{
			DIContainerInfrastructure.GetCoreStateMgr().m_InfoOverlays.HideCharacterOverlay();
		}
	}

	// ---------------------------------------------------------------- rendering

	private void SetupRendering()
	{
		if (m_Root != null)
		{
			return;
		}
		var root = new GameObject("BaconDraft");
		root.layer = Layer;
		root.transform.position = Origin;
		root.transform.parent = m_Battle.transform;
		root.transform.position = Origin;
		m_Root = root.transform;
		var cameraObject = new GameObject("BaconDraftCamera");
		cameraObject.layer = Layer;
		cameraObject.transform.parent = m_Root;
		var camera = cameraObject.AddComponent<Camera>();
		// Copy a game camera's render settings (a camera that differs, e.g. HDR, draws into its own buffer).
		var template = m_Battle.m_SceneryCamera;
		if (template != null)
		{
			camera.CopyFrom(template);
		}
		// CopyFrom also takes the template's layer and transform.
		cameraObject.layer = Layer;
		camera.targetTexture = null;
		camera.rect = new Rect(0f, 0f, 1f, 1f);
		camera.ResetAspect();
		camera.transform.localPosition = new Vector3(0f, 0f, -5000f);
		camera.transform.localRotation = Quaternion.identity;
		camera.transform.localScale = Vector3.one;
		camera.orthographic = true;
		camera.orthographicSize = Height / 2f;
		camera.clearFlags = CameraClearFlags.Depth;
		camera.nearClipPlane = 1f;
		camera.farClipPlane = 12000f;
		camera.allowHDR = false;
		camera.cullingMask = 1 << Layer;
		camera.transparencySortMode = TransparencySortMode.Orthographic;
		// Over the battleground, under the battle's interface.
		var sceneryDepth = template != null ? template.depth : 0f;
		var interfaceDepth = m_Battle.m_InterfaceCamera != null ? m_Battle.m_InterfaceCamera.depth : sceneryDepth + 1f;
		camera.depth = interfaceDepth > sceneryDepth ? (sceneryDepth + interfaceDepth) / 2f : sceneryDepth + 0.5f;
		m_Camera = camera;
		m_Shade = BaconDraftQuad.Create(m_Root, "Shade", null, 1f, 1f, new Color(0f, 0f, 0f, 0f));
		m_Shade.transform.localPosition = new Vector3(0f, 0f, 5000f);
		m_Shade.transform.localScale = new Vector3(Height * 4f, Height * 2f, 1f);
		m_Prompt = BaconDraftQuad.Create(m_Root, "Prompt", null, 1f, 1f, Color.white);
		m_Prompt.gameObject.SetActive(false);
		m_MovesLabel = BaconDraftQuad.Create(m_Root, "MovesLeft", null, 1f, 1f, Color.white);
		m_MovesLabel.gameObject.SetActive(false);
	}

	private void OnDestroy()
	{
		if (Active == this)
		{
			Active = null;
		}
		foreach (var card in m_AllCards.ToList())
		{
			if (card != null)
			{
				card.Destroy();
			}
		}
		if (m_PlayerSide != null)
		{
			m_PlayerSide.ReleaseHero();
		}
		if (m_EnemySide != null)
		{
			m_EnemySide.ReleaseHero();
		}
		if (m_Root != null)
		{
			UnityEngine.Object.Destroy(m_Root.gameObject);
		}
		if (m_OverlayAnchor != null)
		{
			UnityEngine.Object.Destroy(m_OverlayAnchor.gameObject);
		}
	}

	// ---------------------------------------------------------------- tweening

	private void Run(IEnumerator routine)
	{
		StartCoroutine(Track(routine));
	}

	private IEnumerator Track(IEnumerator routine)
	{
		m_Running++;
		try
		{
			yield return StartCoroutine(routine);
		}
		finally
		{
			m_Running--;
		}
	}

	private IEnumerator WaitForAnimations()
	{
		yield return null;
		while (m_Running > 0)
		{
			yield return null;
		}
	}

	public static IEnumerator Wait(float seconds)
	{
		var end = Time.unscaledTime + seconds;
		while (Time.unscaledTime < end)
		{
			yield return null;
		}
	}

	private static IEnumerator Fade(BaconDraftQuad quad, float from, float to, float duration)
	{
		var start = Time.unscaledTime;
		while (quad != null)
		{
			var k = Mathf.Clamp01((Time.unscaledTime - start) / duration);
			quad.Alpha = Mathf.Lerp(from, to, k);
			if (k >= 1f)
			{
				break;
			}
			yield return null;
		}
	}

	public static float EaseOut(float t)
	{
		t = Mathf.Clamp01(t);
		return 1f - (1f - t) * (1f - t) * (1f - t);
	}

	public static float EaseIn(float t)
	{
		t = Mathf.Clamp01(t);
		return t * t * t;
	}

	public static float EaseInOut(float t)
	{
		t = Mathf.Clamp01(t);
		return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
	}

	public static float EaseOutBack(float t)
	{
		t = Mathf.Clamp01(t);
		const float c1 = 1.4f;
		const float c3 = c1 + 1f;
		return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
	}

	// ---------------------------------------------------------------- shared pieces

	private static Material s_Material;

	private static readonly Dictionary<Texture, Material> s_TextureMaterials = new Dictionary<Texture, Material>();

	public static Material MaterialFor(Texture texture)
	{
		if (texture == null)
		{
			if (s_Material == null)
			{
				s_Material = NewMaterial(Texture2D.whiteTexture);
			}
			return s_Material;
		}
		Material material;
		if (!s_TextureMaterials.TryGetValue(texture, out material) || material == null)
		{
			material = NewMaterial(texture);
			s_TextureMaterials[texture] = material;
		}
		return material;
	}

	private static Material NewMaterial(Texture texture)
	{
		var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Transparent Colored");
		var material = new Material(shader);
		material.mainTexture = texture;
		if (material.HasProperty("_RendererColor"))
		{
			material.SetColor("_RendererColor", Color.white);
		}
		if (material.HasProperty("_Flip"))
		{
			material.SetVector("_Flip", Vector4.one);
		}
		return material;
	}

	// A character rig shown outside the battle (on a card or a side): no scale controller, on this director's layer.
	public static CharacterAssetController CreateRig(ICharacter model, Transform parent)
	{
		if (model == null)
		{
			return null;
		}
		// A fresh copy, never one from (or back to) the provider's pool: these lose their scale controller, which
		// battle views need.
		var provider = DIContainerInfrastructure.GetCharacterAssetProvider(false);
		var go = provider.InstantiateObject(model.AssetName, parent, Vector3.zero, Quaternion.identity, false);
		if (go == null)
		{
			return null;
		}
		var rig = go.GetComponent<CharacterAssetController>();
		if (rig == null)
		{
			UnityEngine.Object.Destroy(go);
			return null;
		}
		rig.SetModel(model, false, true, false, false, true);
		foreach (var scaleController in go.GetComponentsInChildren<ScaleController>(true))
		{
			if (ScaleMgr.Instance != null)
			{
				ScaleMgr.Instance.RemoveScaleController(scaleController);
			}
			UnityEngine.Object.Destroy(scaleController);
		}
		go.transform.localPosition = Vector3.zero;
		go.transform.localRotation = Quaternion.identity;
		UnityHelper.SetLayerRecusively(go, Layer);
		foreach (var audio in go.GetComponentsInChildren<AudioSource>(true))
		{
			audio.spatialBlend = 0f;
		}
		rig.PlayIdleAnimation();
		return rig;
	}

	public static void DestroyRig(ICharacter model, CharacterAssetController rig)
	{
		if (rig == null)
		{
			return;
		}
		UnityEngine.Object.Destroy(rig.gameObject);
	}

	// Scales and places a rig so it stands inside a box (feet at bottom, centred), facing left or right.
	public static void FitRig(CharacterAssetController rig, float boxWidth, float boxHeight, float bottom, bool faceRight)
	{
		if (rig == null)
		{
			return;
		}
		var size = rig.ColliderSize;
		var height = Mathf.Max(1f, size.y);
		var width = Mathf.Max(1f, size.x);
		var scale = Mathf.Min(boxHeight / height, boxWidth / width);
		var facing = rig.m_AssetFaction == AssetFaction.Pig ? (faceRight ? -1f : 1f) : (faceRight ? 1f : -1f);
		rig.transform.localScale = new Vector3(scale * facing, scale, scale);
		var offset = rig.ColliderOffset;
		var centreY = offset.y * scale;
		var bottomY = centreY - height * scale / 2f;
		rig.transform.localPosition = new Vector3(0f - offset.x * scale * facing, bottom - bottomY, 0f);
	}
}

// A flat textured quad on the director's layer (vertex-coloured so it can fade).
public class BaconDraftQuad : MonoBehaviour
{
	private Mesh m_Mesh;

	private MeshRenderer m_Renderer;

	private Color m_Color = Color.white;

	private float m_Alpha = 1f;

	public float Alpha
	{
		get
		{
			return m_Alpha;
		}
		set
		{
			m_Alpha = value;
			Apply();
		}
	}

	public Color Color
	{
		get
		{
			return m_Color;
		}
		set
		{
			m_Color = value;
			Apply();
		}
	}

	public static BaconDraftQuad Create(Transform parent, string name, Texture texture, float width, float height, Color color)
	{
		var go = new GameObject(name);
		go.layer = BaconDraftDirector.Layer;
		go.transform.parent = parent;
		go.transform.localPosition = Vector3.zero;
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;
		var quad = go.AddComponent<BaconDraftQuad>();
		quad.m_Mesh = new Mesh { name = name };
		go.AddComponent<MeshFilter>().sharedMesh = quad.m_Mesh;
		quad.m_Renderer = go.AddComponent<MeshRenderer>();
		quad.m_Color = color;
		quad.m_Alpha = color.a;
		quad.SetTexture(texture, width, height);
		return quad;
	}

	public void SetTexture(Texture texture, float width, float height)
	{
		var w = width / 2f;
		var h = height / 2f;
		m_Mesh.Clear();
		m_Mesh.vertices = new[] { new Vector3(-w, -h, 0f), new Vector3(-w, h, 0f), new Vector3(w, h, 0f), new Vector3(w, -h, 0f) };
		m_Mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
		m_Mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
		m_Mesh.RecalculateBounds();
		m_Renderer.sharedMaterial = BaconDraftDirector.MaterialFor(texture);
		Apply();
	}

	private void Apply()
	{
		if (m_Mesh == null)
		{
			return;
		}
		var c = new Color(m_Color.r, m_Color.g, m_Color.b, m_Alpha);
		m_Mesh.colors = new[] { c, c, c, c };
	}

	private void OnDestroy()
	{
		if (m_Mesh != null)
		{
			UnityEngine.Object.Destroy(m_Mesh);
		}
	}
}

// One player's side of the intro: a coloured region with a slanted edge, a light stripe along the edge, and the hero
// ally standing at the edge.
public class BaconDraftSide : MonoBehaviour
{
	private BaconDraftDirector m_Director;

	private Faction m_Faction;

	private Color m_Color;

	private Color m_Light;

	private Mesh m_Mesh;

	private Transform m_HeroHolder;

	private CharacterAssetController m_Hero;

	private ICharacter m_HeroModel;

	private BaconDraftLabel m_NameLabel;

	// The hero's box around its holder (FitRig: 220 x 230, feet at -115).
	private const float HeroHalfWidth = 110f;

	private const float HeroHalfHeight = 115f;

	private float m_Coverage = -1f;

	// How far the side reaches into the screen (the middle of its edge, as a share of the width; negative = off).
	public float Coverage
	{
		get
		{
			return m_Coverage;
		}
		set
		{
			m_Coverage = value;
			Rebuild();
		}
	}

	public static BaconDraftSide Create(BaconDraftDirector director, Transform parent, Faction faction, Color color, Color light, ICharacter hero, string playerName)
	{
		var go = new GameObject(faction == Faction.Birds ? "PlayerSide" : "EnemySide");
		go.layer = BaconDraftDirector.Layer;
		go.transform.parent = parent;
		go.transform.localPosition = new Vector3(0f, 0f, 4000f);
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;
		var side = go.AddComponent<BaconDraftSide>();
		side.m_Director = director;
		side.m_Faction = faction;
		side.m_Color = color;
		side.m_Light = light;
		side.m_Mesh = new Mesh { name = go.name };
		side.m_Mesh.MarkDynamic();
		go.AddComponent<MeshFilter>().sharedMesh = side.m_Mesh;
		go.AddComponent<MeshRenderer>().sharedMaterial = BaconDraftDirector.MaterialFor(null);
		side.m_HeroHolder = new GameObject("Hero").transform;
		side.m_HeroHolder.gameObject.layer = BaconDraftDirector.Layer;
		side.m_HeroHolder.parent = go.transform;
		side.m_HeroHolder.localPosition = new Vector3(0f, 0f, -200f);
		side.m_HeroHolder.localRotation = Quaternion.identity;
		side.m_HeroHolder.localScale = Vector3.one;
		side.m_HeroModel = hero;
		side.m_Hero = BaconDraftDirector.CreateRig(hero, side.m_HeroHolder);
		BaconDraftDirector.FitRig(side.m_Hero, 220f, 230f, -115f, faction == Faction.Birds);
		if (!string.IsNullOrEmpty(playerName))
		{
			side.m_NameLabel = BaconDraftLabel.Create(go.transform, playerName, faction == Faction.Birds ? new Color(0.86f, 0.95f, 1f) : new Color(1f, 0.9f, 0.86f));
		}
		side.Coverage = -0.6f; // off screen until the intro starts
		return side;
	}

	public void PlayHeroCheer()
	{
		if (m_Hero != null)
		{
			m_Hero.PlayCheerAnim();
			m_Hero.PlayAnimationQueued("Idle");
		}
	}

	public void ReleaseHero()
	{
		BaconDraftDirector.DestroyRig(m_HeroModel, m_Hero);
		m_Hero = null;
	}

	// The edge's x at height y.
	private float EdgeX(float y)
	{
		var w = m_Director.Width;
		var mid = m_Faction == Faction.Birds ? -w / 2f + m_Coverage * w : w / 2f - m_Coverage * w;
		return mid - BaconDraftDirector.EdgeSlope * y;
	}

	private void Rebuild()
	{
		var w = m_Director.Width;
		var top = BaconDraftDirector.Height / 2f + 40f;
		var bottom = -top;
		var outer = m_Faction == Faction.Birds ? -w / 2f - 900f : w / 2f + 900f;
		var inward = m_Faction == Faction.Birds ? -1f : 1f;
		var verts = new List<Vector3>();
		var colors = new List<Color>();
		var tris = new List<int>();
		AddQuad(verts, colors, tris, new Vector3(outer, top), new Vector3(EdgeX(top), top), new Vector3(EdgeX(bottom), bottom), new Vector3(outer, bottom), m_Light, m_Color);
		// A light stripe just inside the edge.
		const float gap = 14f;
		const float stripe = 7f;
		var stripeColor = new Color(1f, 1f, 1f, 0.85f);
		AddQuad(verts, colors, tris, new Vector3(EdgeX(top) + inward * (gap + stripe), top, -1f), new Vector3(EdgeX(top) + inward * gap, top, -1f), new Vector3(EdgeX(bottom) + inward * gap, bottom, -1f), new Vector3(EdgeX(bottom) + inward * (gap + stripe), bottom, -1f), stripeColor, stripeColor);
		// A soft darker band along the edge's outside.
		var shadow = new Color(0f, 0f, 0f, 0.25f);
		var clear = new Color(0f, 0f, 0f, 0f);
		AddQuad(verts, colors, tris, new Vector3(EdgeX(top), top, -1f), new Vector3(EdgeX(top) - inward * 18f, top, -1f), new Vector3(EdgeX(bottom) - inward * 18f, bottom, -1f), new Vector3(EdgeX(bottom), bottom, -1f), shadow, shadow, clear, clear);
		m_Mesh.Clear();
		m_Mesh.SetVertices(verts);
		m_Mesh.SetColors(colors);
		m_Mesh.SetTriangles(tris, 0);
		m_Mesh.RecalculateBounds();
		if (m_HeroHolder != null)
		{
			// The hero stands just inside the edge: low on the player's side, high on the opponent's.
			var y = m_Faction == Faction.Birds ? -250f : 230f;
			m_HeroHolder.localPosition = new Vector3(EdgeX(y) + inward * 130f, y, -200f);
			PlaceName(m_HeroHolder.localPosition, w);
		}
	}

	// The player's name sits between the hero ally and the screen edge nearest to it.
	private void PlaceName(Vector3 hero, float w)
	{
		if (m_NameLabel == null)
		{
			return;
		}
		var h = BaconDraftDirector.Height;
		var sideEdgeX = m_Faction == Faction.Birds ? -w / 2f : w / 2f;
		var heightEdgeY = m_Faction == Faction.Birds ? -h / 2f : h / 2f;
		var toSide = Mathf.Abs(sideEdgeX - hero.x) - HeroHalfWidth;
		var toHeightEdge = Mathf.Abs(heightEdgeY - hero.y) - HeroHalfHeight;
		Vector2 position;
		float maxWidth;
		if (toHeightEdge <= toSide)
		{
			var heroEdge = hero.y + Mathf.Sign(heightEdgeY) * HeroHalfHeight;
			position = new Vector2(hero.x, (heroEdge + heightEdgeY) / 2f);
			maxWidth = w * 0.42f;
		}
		else
		{
			var heroEdge = hero.x + Mathf.Sign(sideEdgeX) * HeroHalfWidth;
			position = new Vector2((heroEdge + sideEdgeX) / 2f, hero.y);
			maxWidth = Mathf.Max(120f, toSide - 20f);
		}
		m_NameLabel.Place(position, maxWidth, w, -300f);
	}

	private static void AddQuad(List<Vector3> verts, List<Color> colors, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color top, Color bottom)
	{
		AddQuad(verts, colors, tris, a, b, c, d, top, top, bottom, bottom);
	}

	// a top-left, b top-right, c bottom-right, d bottom-left (any winding; both faces are drawn by the sprite shader).
	private static void AddQuad(List<Vector3> verts, List<Color> colors, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
	{
		var i = verts.Count;
		verts.Add(a);
		verts.Add(b);
		verts.Add(c);
		verts.Add(d);
		colors.Add(ca);
		colors.Add(cb);
		colors.Add(cc);
		colors.Add(cd);
		tris.Add(i);
		tris.Add(i + 1);
		tris.Add(i + 2);
		tris.Add(i);
		tris.Add(i + 2);
		tris.Add(i + 3);
	}

	private void OnDestroy()
	{
		if (m_Mesh != null)
		{
			UnityEngine.Object.Destroy(m_Mesh);
		}
	}
}

// A pig card: front with the pig standing on it and its name, or the back. Face-up cards can be tapped and held.
public class BaconDraftCard : MonoBehaviour
{
	public string NameId { get; private set; }

	public PigGameData Model { get; private set; }

	private Faction m_Owner = Faction.Pigs;

	// The player's cards' pigs face right (toward the opponent), the opponent's face left.
	public Faction Owner
	{
		get
		{
			return m_Owner;
		}
		set
		{
			m_Owner = value;
			FitPig();
		}
	}

	public bool FaceUp { get; private set; }

	public Vector2 Position { get; private set; }

	public float Scale { get; private set; }

	public float Angle { get; private set; }

	private Transform m_Visual;

	private BaconDraftQuad m_Front;

	private BaconDraftQuad m_Back;

	private BaconDraftQuad m_Name;

	private BaconDraftQuad m_Glow;

	private Transform m_RigHolder;

	private CharacterAssetController m_Rig;

	private int m_Order;

	private int m_MoveId;

	private Coroutine m_Reaction;

	public static BaconDraftCard Create(BaconDraftDirector director, Transform parent, string nameId, PigGameData model, bool faceUp)
	{
		var go = new GameObject("Card_" + nameId);
		go.layer = BaconDraftDirector.Layer;
		go.transform.parent = parent;
		go.transform.localRotation = Quaternion.identity;
		var card = go.AddComponent<BaconDraftCard>();
		card.NameId = nameId;
		card.Model = model;
		var collider = go.AddComponent<BoxCollider>();
		collider.size = new Vector3(BaconDraftDirector.CardWidth, BaconDraftDirector.CardHeight, 20f);
		card.m_Visual = new GameObject("Visual").transform;
		card.m_Visual.gameObject.layer = BaconDraftDirector.Layer;
		card.m_Visual.parent = go.transform;
		card.m_Visual.localPosition = Vector3.zero;
		card.m_Visual.localRotation = Quaternion.identity;
		card.m_Visual.localScale = Vector3.one;
		var w = BaconDraftDirector.CardWidth;
		var h = BaconDraftDirector.CardHeight;
		card.m_Glow = BaconDraftQuad.Create(card.m_Visual, "Glow", Resources.Load<Texture2D>("BaconDraft/CardGlow"), w + 60f, h + 60f, new Color(1f, 0.86f, 0.25f, 0.95f));
		card.m_Glow.transform.localPosition = new Vector3(0f, 0f, 24f);
		card.m_Glow.gameObject.SetActive(false);
		card.m_Front = BaconDraftQuad.Create(card.m_Visual, "Front", Resources.Load<Texture2D>("BaconDraft/CardFront"), w, h, Color.white);
		card.m_Front.transform.localPosition = new Vector3(0f, 0f, 16f);
		card.m_Back = BaconDraftQuad.Create(card.m_Visual, "Back", Resources.Load<Texture2D>("BaconDraft/CardBack"), w, h, Color.white);
		card.m_Back.transform.localPosition = new Vector3(0f, 0f, 16f);
		var nameTexture = Resources.Load<Texture2D>("BaconDraft/Names/" + nameId);
		if (nameTexture != null)
		{
			var nameWidth = w * 0.9f;
			card.m_Name = BaconDraftQuad.Create(card.m_Visual, "Name", nameTexture, nameWidth, nameWidth * nameTexture.height / nameTexture.width, Color.white);
			card.m_Name.transform.localPosition = new Vector3(0f, 0f - h * 0.39f, -16f);
		}
		card.m_RigHolder = new GameObject("Pig").transform;
		card.m_RigHolder.gameObject.layer = BaconDraftDirector.Layer;
		card.m_RigHolder.parent = card.m_Visual;
		card.m_RigHolder.localPosition = Vector3.zero;
		card.m_RigHolder.localRotation = Quaternion.identity;
		card.m_RigHolder.localScale = Vector3.one;
		card.m_Rig = BaconDraftDirector.CreateRig(model, card.m_RigHolder);
		card.FitPig();
		card.SetFaceUp(faceUp);
		return card;
	}

	// Feet on the card's ground, above the name ribbon.
	private void FitPig()
	{
		var w = BaconDraftDirector.CardWidth;
		var h = BaconDraftDirector.CardHeight;
		BaconDraftDirector.FitRig(m_Rig, w * 0.8f, h * 0.6f, 0f - h * 0.3f, m_Owner == Faction.Birds);
	}

	public void SetOrder(int order)
	{
		m_Order = order;
		ApplyTransform();
	}

	public void Place(Vector2 position, float scale, float angle)
	{
		Position = position;
		Scale = scale;
		Angle = angle;
		ApplyTransform();
	}

	private void ApplyTransform()
	{
		transform.localPosition = new Vector3(Position.x, Position.y, Mathf.Max(-4000f, 3000f - m_Order * 60f));
		transform.localRotation = Quaternion.Euler(0f, 0f, Angle);
		transform.localScale = new Vector3(Scale, Scale, Scale);
	}

	public IEnumerator MoveTo(Vector2 position, float scale, float angle, float duration, float delay, Func<float, float> ease = null)
	{
		var id = ++m_MoveId;
		if (delay > 0f)
		{
			yield return BaconDraftDirector.Wait(delay);
		}
		if (id != m_MoveId || this == null)
		{
			yield break;
		}
		ease = ease ?? BaconDraftDirector.EaseInOut;
		var fromPosition = Position;
		var fromScale = Scale;
		var fromAngle = Angle;
		var start = Time.unscaledTime;
		while (this != null && id == m_MoveId)
		{
			var k = duration <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - start) / duration);
			var e = ease(k);
			Place(Vector2.LerpUnclamped(fromPosition, position, e), Mathf.LerpUnclamped(fromScale, scale, e), Mathf.LerpUnclamped(fromAngle, angle, e));
			if (k >= 1f)
			{
				break;
			}
			yield return null;
		}
	}

	public IEnumerator Flip(bool faceUp, float duration, float delay = 0f)
	{
		if (delay > 0f)
		{
			yield return BaconDraftDirector.Wait(delay);
		}
		var half = duration / 2f;
		var start = Time.unscaledTime;
		while (this != null)
		{
			var k = Mathf.Clamp01((Time.unscaledTime - start) / half);
			m_Visual.localScale = new Vector3(1f - k, 1f + 0.08f * k, 1f);
			if (k >= 1f)
			{
				break;
			}
			yield return null;
		}
		if (this == null)
		{
			yield break;
		}
		SetFaceUp(faceUp);
		start = Time.unscaledTime;
		while (this != null)
		{
			var k = Mathf.Clamp01((Time.unscaledTime - start) / half);
			m_Visual.localScale = new Vector3(k, 1.08f - 0.08f * k, 1f);
			if (k >= 1f)
			{
				break;
			}
			yield return null;
		}
	}

	private void SetFaceUp(bool faceUp)
	{
		FaceUp = faceUp;
		m_Front.gameObject.SetActive(faceUp);
		m_Back.gameObject.SetActive(!faceUp);
		if (m_Name != null)
		{
			m_Name.gameObject.SetActive(faceUp);
		}
		m_RigHolder.gameObject.SetActive(faceUp);
		if (faceUp && m_Rig != null)
		{
			m_Rig.PlayIdleAnimation();
		}
	}

	public void SetHighlighted(bool highlighted)
	{
		m_Glow.gameObject.SetActive(highlighted);
	}

	public void PlayCheer()
	{
		if (m_Rig != null && FaceUp)
		{
			m_Rig.PlayCheerAnim();
			m_Rig.PlayAnimationQueued("Idle");
		}
	}

	// The end of the battle: the card's pig cheers (its side won) or mourns, a few times over.
	public void React(bool won)
	{
		if (m_Reaction != null)
		{
			StopCoroutine(m_Reaction);
		}
		m_Reaction = StartCoroutine(ReactLoop(won));
	}

	private IEnumerator ReactLoop(bool won)
	{
		for (var i = 0; i < 3 && m_Rig != null; i++)
		{
			if (won)
			{
				m_Rig.PlayCheerAnim();
				yield return BaconDraftDirector.Wait(Mathf.Max(0.4f, m_Rig.GetCheerAnimationLength()));
			}
			else
			{
				m_Rig.PlayMournAnim();
				yield return BaconDraftDirector.Wait(Mathf.Max(0.4f, m_Rig.GetMournAnimationLength()));
			}
		}
	}

	public void Destroy()
	{
		BaconDraftDirector.DestroyRig(Model, m_Rig);
		m_Rig = null;
		UnityEngine.Object.Destroy(gameObject);
	}
}

// A line of text on the director's layer in the game's font, with a dark outline (copies drawn around it).
public class BaconDraftLabel : MonoBehaviour
{
	private const float TextHeight = 44f;

	private const float OutlineWidth = 3.5f;

	private static readonly Color Outline = new Color32(40, 26, 8, 255);

	private readonly List<TextMesh> m_Meshes = new List<TextMesh>();

	private TextMesh m_Main;

	private float m_MaxWidth = float.MaxValue;

	private float m_ScreenWidth;

	private Vector2 m_Wanted;

	private float m_Z;

	private bool m_Fitted;

	public static BaconDraftLabel Create(Transform parent, string text, Color color)
	{
		var font = Resources.Load<Font>("BaconDraft/NameFont");
		if (font == null)
		{
			return null;
		}
		var go = new GameObject("Name");
		go.layer = BaconDraftDirector.Layer;
		go.transform.parent = parent;
		go.transform.localPosition = Vector3.zero;
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;
		var label = go.AddComponent<BaconDraftLabel>();
		var offsets = new List<Vector2>();
		for (var i = 0; i < 8; i++)
		{
			var angle = i * Mathf.PI / 4f;
			offsets.Add(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * OutlineWidth);
		}
		foreach (var offset in offsets)
		{
			label.m_Meshes.Add(label.AddMesh(font, text, Outline, new Vector3(offset.x, offset.y, 1f)));
		}
		label.m_Main = label.AddMesh(font, text, color, Vector3.zero);
		label.m_Meshes.Add(label.m_Main);
		return label;
	}

	private TextMesh AddMesh(Font font, string text, Color color, Vector3 offset)
	{
		var go = new GameObject("Text");
		go.layer = BaconDraftDirector.Layer;
		go.transform.parent = transform;
		go.transform.localPosition = offset;
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;
		var mesh = go.AddComponent<TextMesh>();
		mesh.font = font;
		mesh.fontSize = 64;
		mesh.characterSize = TextHeight / 6.4f;
		mesh.anchor = TextAnchor.MiddleCenter;
		mesh.alignment = TextAlignment.Center;
		mesh.color = color;
		mesh.text = text;
		go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
		return mesh;
	}

	// Centre at position (kept inside the screen), no wider than maxWidth.
	public void Place(Vector2 position, float maxWidth, float screenWidth, float z)
	{
		m_Wanted = position;
		m_MaxWidth = maxWidth;
		m_ScreenWidth = screenWidth;
		m_Z = z;
		Apply();
	}

	private void Apply()
	{
		var width = Width();
		var scale = width > m_MaxWidth && width > 0f ? m_MaxWidth / width : 1f;
		transform.localScale = new Vector3(scale, scale, 1f);
		var half = width * scale / 2f + 16f;
		var x = m_ScreenWidth > 0f ? Mathf.Clamp(m_Wanted.x, -m_ScreenWidth / 2f + half, m_ScreenWidth / 2f - half) : m_Wanted.x;
		transform.localPosition = new Vector3(x, m_Wanted.y, m_Z);
	}

	// The text's unscaled width (its mesh is built once the font has the glyphs).
	private float Width()
	{
		if (m_Main == null)
		{
			return 0f;
		}
		var renderer = m_Main.GetComponent<MeshRenderer>();
		var scale = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));
		return renderer != null ? renderer.bounds.size.x / scale : 0f;
	}

	private void LateUpdate()
	{
		// The first frames have no mesh yet; fit again once it is there.
		if (!m_Fitted && Width() > 0f)
		{
			m_Fitted = true;
			Apply();
		}
	}
}
