using System.Collections;
using ABH.GameDatas.Battle;
using ABH.GameDatas.Interfaces;
using UnityEngine;

public class CharacterHealthBar : MonoBehaviour
{
	protected ICombatant m_Model;

	[SerializeField]
	private UISprite m_ChangedBar;

	[SerializeField]
	private UISprite m_CurrentBar;

	[SerializeField]
	private UILabel m_InitiativeValue;

	[SerializeField]
	protected UILabel m_BossLevel;

	[SerializeField]
	private GameObject m_SpacerPrefab;

	[SerializeField]
	private float m_HealthBarsize;

	[SerializeField]
	private Transform m_SpacerParent;

	// HealthBarStyle: the battle view this bar hangs under (null outside battle), the Minimized floor its lines were
	// built on, and a line rebuild asked for while the bar was inactive
	private CharacterControllerBattleGroundBase m_BattleView;

	private int m_SpacerFloor = -1;

	private bool m_SpacersPending;

	private int m_SpacerBuild;

	private int m_SpacerStyle = -1;

	public int SpacerFloor
	{
		get { return m_SpacerFloor; }
	}

	// For the hover health preview (HealthBarPreview)
	public UISprite CurrentBar
	{
		get { return m_CurrentBar; }
	}

	public UISprite ChangedBar
	{
		get { return m_ChangedBar; }
	}

	public ICombatant Model
	{
		get { return m_Model; }
	}

	public virtual void SetModel(ICombatant model)
	{
		m_Model = model;
		RegisterEventHandler();
		OnHealthChanged(model.CurrentHealth, model.CurrentHealth);
		if (GetComponent<Animation>() != null)
		{
			GetComponent<Animation>().Play("HealthBar_Show");
		}
		RefreshInitative();
		if (model is BossCombatant && m_BossLevel || model.CombatantNameId.Contains("hogrider"))
		{
			if (DIContainerInfrastructure.GetCurrentPlayer().Data.WorldBoss == null)
			{
				m_BossLevel.text = "0";
			}
			else
			{
				m_BossLevel.text = DIContainerInfrastructure.GetCurrentPlayer().Data.WorldBoss.DeathCount.ToString();
			}
		}
		m_BattleView = GetComponentInParent<CharacterControllerBattleGroundBase>();
		if (m_BattleView != null && GetComponent<HealthBarHider>() == null)
		{
			gameObject.AddComponent<HealthBarHider>();
		}
		RefreshSpacers();
	}

	// Rebuilds the chunk lines (the health bar style or the battle's weakest combatant changed).
	public void RefreshSpacers()
	{
		if (m_SpacerPrefab == null || m_SpacerParent == null || m_Model == null)
		{
			return;
		}
		if (!gameObject.activeInHierarchy)
		{
			m_SpacersPending = true;
			return;
		}
		m_SpacersPending = false;
		StartCoroutine(SetHealthBarSpacer());
	}

	protected virtual void OnEnable()
	{
		HealthBarStyle.Changed += OnHealthBarStyleChanged;
		// also catches a style picked in the pause menu while this bar was switched off
		if (m_SpacersPending || (m_SpacerStyle >= 0 && m_SpacerStyle != (int)HealthBarStyle.Current))
		{
			RefreshSpacers();
		}
	}

	protected virtual void OnDisable()
	{
		HealthBarStyle.Changed -= OnHealthBarStyleChanged;
	}

	private void OnHealthBarStyleChanged()
	{
		RefreshSpacers();
	}

	public void RefreshInitative()
	{
		if (m_InitiativeValue)
		{
			m_InitiativeValue.text = m_Model.CurrentInitiative.ToString();
		}
	}

	public void Focus()
	{
		if (GetComponent<Animation>() != null)
		{
			GetComponent<Animation>().Play("HealthBar_InitiativeFocus");
		}
	}

	protected void RegisterEventHandler()
	{
		DeregisterEventHandler();
		if (m_Model != null)
		{
			m_Model.HealthChanged += OnHealthChanged;
		}
	}

	protected void DeregisterEventHandler()
	{
		if (m_Model != null)
		{
			m_Model.HealthChanged -= OnHealthChanged;
		}
	}

	protected virtual void OnHealthChanged(float oldHealth, float newHealth)
	{
		if (!GetComponent<Animation>().IsPlaying("HealthBar_Show") && base.gameObject.activeSelf && base.gameObject.activeSelf)
		{
			StartCoroutine(ChangeHealthBar(m_Model.ModifiedHealth, oldHealth, newHealth));
		}
	}

	protected virtual IEnumerator ChangeHealthBar(float maxHealth, float oldHealth, float newHealth)
	{
		if (oldHealth == newHealth)
		{
			m_ChangedBar.fillAmount = newHealth / maxHealth;
			m_CurrentBar.fillAmount = newHealth / maxHealth;
			yield break;
		}
		if (oldHealth >= newHealth)
		{
			m_ChangedBar.spriteName = "Healthbar_Small_Bar_Damage";
			if (GetComponent<Animation>() != null)
			{
				GetComponent<Animation>().Play("HealthBar_Damage");
			}
		}
		else
		{
			m_ChangedBar.spriteName = "Healthbar_Small_Bar_Heal";
			if (GetComponent<Animation>() != null)
			{
				GetComponent<Animation>().Play("HealthBar_Heal");
			}
		}
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeForShowHealthBarChangeInSec);
		m_ChangedBar.fillAmount = oldHealth / maxHealth;
		m_CurrentBar.fillAmount = newHealth / maxHealth;
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeForSetCurrentHealthBarInSec);
		yield return StartCoroutine(ChangeValueOverTime(m_ChangedBar, maxHealth, oldHealth, newHealth, DIContainerLogic.GetPacingBalancing().TimeForFillHealthBarChangedInSec));
		if (!m_Model.IsAlive && DIContainerInfrastructure.LocationStateMgr == null)
		{
			StartCoroutine(RemoveHealthBar());
		}
	}

	public void EmptyBarOverTime(float time)
	{
		StartCoroutine(EmptyBarAndRemove(time));
	}

	protected IEnumerator EmptyBarAndRemove(float time)
	{
		yield return StartCoroutine(ChangeValueOverTime(m_CurrentBar, m_Model.ModifiedHealth, m_Model.CurrentHealth, 0f, time));
		StartCoroutine(RemoveHealthBar());
	}

	protected IEnumerator ChangeValueOverTime(UISprite bar, float maxHealth, float oldValue, float newValue, float time)
	{
		var delta = newValue - oldValue;
		var absDelta = Mathf.Abs(delta);
		var step = delta / time;
		var absStep = Mathf.Abs(step);
		var timeLeft = time;
		var currentDelta = 0f;
		while (timeLeft > 0f)
		{
			yield return new WaitForEndOfFrame();
			timeLeft -= Time.deltaTime;
			bar.fillAmount = (oldValue + delta * Mathf.Min(1f, 1f - timeLeft / time)) / maxHealth;
		}
	}

	public IEnumerator RemoveHealthBar()
	{
		if (GetComponent<Animation>() != null)
		{
			GetComponent<Animation>().Play("HealthBar_Hide");
			yield return new WaitForSeconds(GetComponent<Animation>()["HealthBar_Hide"].length);
		}
		Object.Destroy(base.gameObject);
	}

	private void OnDestroy()
	{
		DeregisterEventHandler();
	}

	public virtual void UpdateHealth()
	{
		StartCoroutine(ChangeBarAfterDelay());
	}

	protected IEnumerator ChangeBarAfterDelay()
	{
		yield return new WaitForSeconds(0.3f);
		m_ChangedBar.fillAmount = m_Model.CurrentHealth / m_Model.ModifiedHealth;
		m_CurrentBar.fillAmount = m_Model.CurrentHealth / m_Model.ModifiedHealth;
	}

	private IEnumerator SetHealthBarSpacer()
	{
		var build = ++m_SpacerBuild;
		foreach (Transform spacer in m_SpacerParent.transform)
		{
			Object.Destroy(spacer.gameObject);
		}
		yield return new WaitForEndOfFrame();
		if (build != m_SpacerBuild)
		{
			yield break; // a newer rebuild took over
		}
		int amountOfSpacers;
		m_SpacerStyle = (int)HealthBarStyle.Current;
		if (m_BattleView != null)
		{
			amountOfSpacers = HealthBarStyle.SpacerAmount(m_BattleView, m_Model.ModifiedHealth, out var floor);
			var floorChanged = floor != m_SpacerFloor;
			m_SpacerFloor = floor;
			if (floorChanged)
			{
				HealthBarStyle.RebalanceOthers(m_BattleView, this, floor);
			}
		}
		else
		{
			amountOfSpacers = ClassicSpacerAmount(m_Model.ModifiedHealth);
		}
		if (amountOfSpacers != 0)
		{
			for (var i = 1; i <= amountOfSpacers; i++)
			{
				var spacerBar = Object.Instantiate(m_SpacerPrefab);
				spacerBar.transform.parent = m_SpacerParent.transform;
				spacerBar.transform.localScale = Vector3.one;
				var unevenXpos = m_HealthBarsize / ((float)amountOfSpacers + 1f) * (float)i;
				var roundedXpos = (int)(unevenXpos / 2f) * 2;
				spacerBar.transform.localPosition = new Vector3(roundedXpos, 0f, 0f);
			}
		}
	}

	// The original chunk lines: none up to HPChunksLowest max HP, one more per HPChunkSteps multiple, MaxHPChunks past
	// HPChunksHighest.
	public static int ClassicSpacerAmount(float modifiedHealth)
	{
		var balancingData = DIContainerBalancing.GameConstantsBalancingDataProvider;
		var maxHPChunks = balancingData.MaxHPChunks;
		var hPChunkSteps = balancingData.HPChunkSteps;
		var hPChunksLowest = balancingData.HPChunksLowest;
		var hPChunksHighest = balancingData.HPChunksHighest;
		if (hPChunkSteps <= 0f)
		{
			return 0;
		}
		var num = 0;
		for (float num2 = hPChunksLowest; num2 < (float)hPChunksHighest; num2 *= hPChunkSteps)
		{
			if (modifiedHealth <= num2)
			{
				return num;
			}
			num++;
		}
		return maxHPChunks;
	}
}
