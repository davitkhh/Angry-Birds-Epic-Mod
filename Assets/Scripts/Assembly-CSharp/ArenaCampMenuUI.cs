using System.Collections;
using UnityEngine;

public class ArenaCampMenuUI : MonoBehaviour
{
    [SerializeField]
    public UIInputTrigger WorldMapButton;

    [SerializeField]
    public GameObject m_RankedMatchLoadingSpinner;

    [SerializeField]
    public GameObject m_RankedMatchButtonLoadingBody;

    [SerializeField]
    public GameObject m_RankedMatchButtonStandardBody;

    [SerializeField]
    public Material m_DesaturatedMaterial;

    private Material m_saturatedMaterial;

    [SerializeField]
    public UIInputTrigger PvECampButton;

    [SerializeField]
    public UIInputTrigger StartPvpButton;

    [SerializeField]
    public Animation m_WorldMapButtonAnimation;

    [SerializeField]
    public Animation m_PvpButtonAnimation;

    [SerializeField]
    public PvpBannerUI m_PvpBanner;

    private ArenaCampStateMgr m_CampStateMgr;

    private bool m_IsLeaving;

    [SerializeField]
    private GameObject m_rankedMatchButtonLocked;

	// The game mode button, built at runtime from the ranked match button: it sits in the corner and the ranked button
	// moves one slot to its left. For now it opens Bacon Draft directly (ArenaCampStateMgr.OpenGameModes).
	private UIInputTrigger m_GameModesButton;

	private const float GameModesButtonSpacing = 150f;

	private const string GameModesIconPath = "BaconDraft/GameModesIcon";

	// The ranked (banner) play button is a wide pill: a yellow play section (left 30%) and a preview window of the mode
	// (right 70%). Art: ArtSource/ArenaPlayButton/make_button.py. Same height as the round buttons, ~2.2x as wide.
	private const string RankedBodyPath = "UI/ArenaRankedPlay_Body";
	private const string RankedBodyGreyPath = "UI/ArenaRankedPlay_Body_Grey";
	private const string RankedIconPath = "UI/ArenaRankedPlay_Icon";
	private const int RankedButtonWidth = 278;
	private const int RankedButtonHeight = 126;
	private const float RankedPlaySectionShare = 0.3f;
    
	private IEnumerator Start()
	{
		CreateGameModesButton();
		ReshapeRankedButton();
		GetComponent<UIPanel>().enabled = true;
		yield return StartCoroutine(EnterCoroutine());
	}

	public void Enter()
	{
		StartCoroutine(EnterCoroutine());
	}

	public void Leave()
	{
		StartCoroutine(LeaveCoroutine());
	}

	private IEnumerator EnterCoroutine()
	{
		m_WorldMapButtonAnimation.Play("Button_Medium_BL_Enter");
		m_PvpButtonAnimation.Play("Button_Medium_BR_Enter");
		if (!ClientInfo.IsFriend)
		{
			WorldMapButton.transform.Find("Animation/Icon").GetComponent<UISprite>().spriteName = "WorldMap";
			PvECampButton.gameObject.SetActive(true);
			DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.EnterLevelDisplay();
		}
		else
		{
			WorldMapButton.transform.Find("Animation/Icon").GetComponent<UISprite>().spriteName = "Back";
			PvECampButton.gameObject.SetActive(false);
			DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.LeaveLevelDisplay();
		}
		SetupRankedMatchButton();
		InvokeRepeating("CheckIfOpponentIsAvailable", 1f, 1f);
		m_PvpBanner.gameObject.SetActive(true);
		m_PvpBanner.Enter(m_CampStateMgr);
		yield return new WaitForSeconds(m_WorldMapButtonAnimation["Button_Medium_BL_Enter"].length);
		RegisterEventHandlers();
	}

	private void CheckIfOpponentIsAvailable()
	{
		if (!DIContainerLogic.PvPSeasonService.IsCurrentPvPTurnAvailable(DIContainerInfrastructure.GetCurrentPlayer()) || DIContainerInfrastructure.GetCurrentPlayer().CurrentPvPSeasonGameData.CurrentSeasonTurn.CurrentPvPOpponent == null)
		{
			if (!m_RankedMatchLoadingSpinner.activeInHierarchy)
			{
				SetupRankedMatchButton();
			}
		}
		else if (m_RankedMatchLoadingSpinner.activeInHierarchy)
		{
			SetupRankedMatchButton();
		}
	}

	public void SetupRankedMatchButton()
	{
		if (!DIContainerLogic.PvPSeasonService.IsCurrentPvPTurnAvailable(DIContainerInfrastructure.GetCurrentPlayer()) || DIContainerInfrastructure.GetCurrentPlayer().CurrentPvPSeasonGameData.CurrentSeasonTurn.CurrentPvPOpponent == null)
		{
			m_RankedMatchButtonStandardBody.gameObject.SetActive(false);
			m_RankedMatchLoadingSpinner.gameObject.SetActive(true);
		}
		else
		{
			m_RankedMatchButtonStandardBody.gameObject.SetActive(true);
			m_RankedMatchLoadingSpinner.gameObject.SetActive(false);
		}
	}

	private IEnumerator LeaveCoroutine()
	{
		DeRegisterEventHandlers();
		m_WorldMapButtonAnimation.Play("Button_Medium_BL_Leave");
		m_PvpButtonAnimation.Play("Button_Medium_BR_Leave");
		if (!ClientInfo.IsFriend)
		{
			DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.LeaveLevelDisplay();
		}
		yield return new WaitForSeconds(m_WorldMapButtonAnimation["Button_Medium_BL_Leave"].length);
	}

	private void RegisterEventHandlers()
	{
		DeRegisterEventHandlers();
		DIContainerInfrastructure.BackButtonMgr.RegisterAction(0, HandleBackButton);
		if (WorldMapButton)
		{
			WorldMapButton.Clicked += OnWorldMapButtonClicked;
		}
		if (StartPvpButton)
		{
			StartPvpButton.Clicked += StartRankedMatch;
		}
		if (PvECampButton)
		{
			PvECampButton.Clicked += OnCampButtonClicked;
		}
		if (m_GameModesButton)
		{
			m_GameModesButton.Clicked += OnGameModesClicked;
		}
	}

	private void DeRegisterEventHandlers()
	{
		DIContainerInfrastructure.BackButtonMgr.DeRegisterAction(0);
		if (WorldMapButton)
		{
			WorldMapButton.Clicked -= OnWorldMapButtonClicked;
		}
		if (StartPvpButton)
		{
			StartPvpButton.Clicked -= StartRankedMatch;
		}
		if (PvECampButton)
		{
			PvECampButton.Clicked -= OnCampButtonClicked;
		}
		if (m_GameModesButton)
		{
			m_GameModesButton.Clicked -= OnGameModesClicked;
		}
	}

	private void OnGameModesClicked()
	{
		if (m_CampStateMgr == null || ClientInfo.IsFriend)
		{
			return;
		}
		m_CampStateMgr.OpenGameModes();
	}

	private void CreateGameModesButton()
	{
		if (m_GameModesButton != null || StartPvpButton == null)
		{
			return;
		}
		var original = StartPvpButton.transform;
		var clone = UnityEngine.Object.Instantiate(original.gameObject);
		clone.name = "Button_GameModes";
		clone.transform.parent = original.parent;
		clone.transform.localPosition = original.localPosition;
		clone.transform.localRotation = original.localRotation;
		clone.transform.localScale = original.localScale;
		original.localPosition += new Vector3(0f - GameModesButtonSpacing, 0f, 0f);
		// The clone shows the ready body only: no loading spinner, lock or ranked icon.
		SetCloneActive(original, clone.transform, m_RankedMatchButtonStandardBody, true);
		SetCloneActive(original, clone.transform, m_RankedMatchButtonLoadingBody, false);
		SetCloneActive(original, clone.transform, m_RankedMatchLoadingSpinner, false);
		SetCloneActive(original, clone.transform, m_rankedMatchButtonLocked, false);
		var icon = clone.transform.Find("Animation/Icon");
		if (icon != null)
		{
			var sprite = icon.GetComponent<UISprite>();
			var texture = Resources.Load<Texture2D>(GameModesIconPath);
			if (sprite != null && texture != null)
			{
				var go = new GameObject("GameModesIcon");
				go.layer = icon.gameObject.layer;
				go.transform.parent = icon.parent;
				go.transform.localPosition = icon.localPosition;
				go.transform.localRotation = Quaternion.identity;
				go.transform.localScale = Vector3.one;
				var uiTexture = go.AddComponent<UITexture>();
				uiTexture.mainTexture = texture;
				uiTexture.width = 92;
				uiTexture.height = 92;
				uiTexture.depth = sprite.depth;
				icon.gameObject.SetActive(false);
			}
		}
		m_GameModesButton = clone.GetComponent<UIInputTrigger>();
	}

	// Turns the round ranked button into the wide play button. Runs after CreateGameModesButton (the clone stays round).
	// The button's centre moves left so its right edge keeps the gap to the game mode button that the round one had.
	private void ReshapeRankedButton()
	{
		if (StartPvpButton == null)
		{
			return;
		}
		var body = Resources.Load<Texture2D>(RankedBodyPath);
		var bodyGrey = Resources.Load<Texture2D>(RankedBodyGreyPath);
		var playIcon = Resources.Load<Texture2D>(RankedIconPath);
		if (body == null || bodyGrey == null || playIcon == null)
		{
			return;
		}
		var button = StartPvpButton.transform;
		var roundSize = 126f;
		var standardSprite = m_RankedMatchButtonStandardBody != null ? m_RankedMatchButtonStandardBody.GetComponent<UISprite>() : null;
		if (standardSprite != null)
		{
			roundSize = standardSprite.width;
		}
		button.localPosition -= new Vector3(RankedButtonWidth * 0.5f - roundSize * 0.5f, 0f, 0f);
		ReplaceWithTexture(m_RankedMatchButtonStandardBody, body, RankedButtonWidth, RankedButtonHeight, Vector3.zero);
		ReplaceWithTexture(m_RankedMatchButtonLoadingBody, bodyGrey, RankedButtonWidth, RankedButtonHeight, Vector3.zero);
		// Centre of the play section, nudged right a little because a triangle's visual centre sits left of its box.
		var playCentre = new Vector3(-RankedButtonWidth * 0.5f + RankedButtonWidth * RankedPlaySectionShare * 0.5f + 3f, -2f, 0f);
		var icon = button.Find("Animation/Icon");
		if (icon != null)
		{
			icon.localPosition = new Vector3(playCentre.x, playCentre.y, icon.localPosition.z);
			ReplaceWithTexture(icon.gameObject, playIcon, 48, 63, Vector3.zero);
		}
		if (m_RankedMatchLoadingSpinner != null)
		{
			var spinner = m_RankedMatchLoadingSpinner.transform;
			spinner.localPosition = new Vector3(playCentre.x, playCentre.y, spinner.localPosition.z);
		}
		if (m_rankedMatchButtonLocked != null)
		{
			var locked = m_rankedMatchButtonLocked.transform;
			locked.localPosition = new Vector3(-RankedButtonWidth * 0.5f + 24f, locked.localPosition.y, locked.localPosition.z);
		}
		var box = button.GetComponent<BoxCollider>();
		if (box != null)
		{
			box.center = new Vector3(0f, box.center.y, box.center.z);
			box.size = new Vector3(RankedButtonWidth, RankedButtonHeight, box.size.z);
		}
	}

	// Hides a part's UISprite and shows a texture in its place (a child, so the part's SetActive still governs it).
	private static void ReplaceWithTexture(GameObject part, Texture2D texture, int width, int height, Vector3 offset)
	{
		if (part == null)
		{
			return;
		}
		var sprite = part.GetComponent<UISprite>();
		var go = new GameObject(texture.name);
		go.layer = part.layer;
		go.transform.parent = part.transform;
		go.transform.localPosition = offset;
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;
		var uiTexture = go.AddComponent<UITexture>();
		uiTexture.mainTexture = texture;
		uiTexture.width = width;
		uiTexture.height = height;
		uiTexture.depth = sprite != null ? sprite.depth : 0;
		if (sprite != null)
		{
			sprite.enabled = false;
		}
	}

	// The clone's copy of one of the ranked button's parts (found by its sibling path under the button).
	private static void SetCloneActive(Transform original, Transform clone, GameObject part, bool active)
	{
		if (part == null || !part.transform.IsChildOf(original))
		{
			return;
		}
		var path = new System.Collections.Generic.List<int>();
		for (var t = part.transform; t != original; t = t.parent)
		{
			path.Insert(0, t.GetSiblingIndex());
		}
		var target = clone;
		foreach (var index in path)
		{
			if (index >= target.childCount)
			{
				return;
			}
			target = target.GetChild(index);
		}
		target.gameObject.SetActive(active);
	}

	private void OnCampButtonClicked()
	{
		DeRegisterEventHandlers();
		StartCoroutine(LeaveCoroutine());
		DIContainerInfrastructure.GetCoreStateMgr().GotoCampScreen();
	}

	private void HandleBackButton()
	{
		DebugLog.Log("Pressed Back Button: " + GetType());
		DIContainerInfrastructure.TutorialMgr.ShowTutorialGuideIfNecessary("back_button_pressed", string.Empty);
		DIContainerInfrastructure.GetCoreStateMgr().m_InfoOverlays.HideAllTooltips();
		m_IsLeaving = true;
		OnWorldMapButtonClicked();
	}

	private void OnMainMenuButtonClicked()
	{
		DeRegisterEventHandlers();
		StartCoroutine(LeaveCoroutine());
		DIContainerInfrastructure.GetCoreStateMgr().GoToMainMenu(DIContainerInfrastructure.GetCoreStateMgr().GotoCampScreen);
	}

	private void OnWorldMapButtonClicked()
	{
		DeRegisterEventHandlers();
		StartCoroutine(LeaveCoroutine());
		if (ClientInfo.IsFriend)
		{
			DIContainerInfrastructure.GetCoreStateMgr().GotoCampScreen();
		}
		else if (DIContainerInfrastructure.GetCoreStateMgr().m_ChronicleCave)
		{
			DIContainerInfrastructure.GetCoreStateMgr().GotoChronlicleCave();
		}
		else
		{
			DIContainerInfrastructure.GetCoreStateMgr().GotoWorldMap();
		}
	}

	private void OnDisable()
	{
		DeRegisterEventHandlers();
	}

	public void SetCampStateMgr(ArenaCampStateMgr mgr)
	{
		m_CampStateMgr = mgr;
		m_PvpBanner.Enter(mgr);
	}

	private void StartRankedMatch()
	{
		var currentPvPSeasonGameData = DIContainerInfrastructure.GetCurrentPlayer().CurrentPvPSeasonGameData;
		if (DIContainerLogic.PvPSeasonService.IsCurrentPvPTurnAvailable(DIContainerInfrastructure.GetCurrentPlayer()) && DIContainerInfrastructure.GetCurrentPlayer().CurrentPvPSeasonGameData.CurrentSeasonTurn.CurrentPvPOpponent != null)
		{
			if (DIContainerLogic.PvPSeasonService.IsWaitingForConfirmation(currentPvPSeasonGameData) && currentPvPSeasonGameData.CurrentSeasonTurn.IsResultValid)
			{
				m_CampStateMgr.ShowPvPTurnResultScreen();
			}
			else if (DIContainerLogic.PvPSeasonService.IsPvPTurnRunning(currentPvPSeasonGameData))
			{
				m_CampStateMgr.StartRankedMatch();
			}
		}
	}
}