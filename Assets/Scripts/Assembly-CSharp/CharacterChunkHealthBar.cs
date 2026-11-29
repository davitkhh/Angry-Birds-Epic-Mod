using System.Collections;
using System.Collections.Generic;
using ABH.GameDatas.Battle;
using ABH.GameDatas.Interfaces;
using UnityEngine;

// The world-map event boss bar: m_HealthChunks are gems (2 rows of 10 in a UIGrid) that pop as the boss loses HP.
// HealthBarStyle decides the look, re-applied whenever the style button is clicked:
//   Classic   - all 20 gems.
//   Minimized - the first row only (10 gems, each 10% of the boss), slightly bigger and centred vertically.
//   NoChunks  - the gems hidden, one red fill (the atlas' white "Fill" sprite tinted) on a brown track instead.
//   Hidden    - Classic layout under a HealthBarHider (panel alpha 0).
public class CharacterChunkHealthBar : CharacterHealthBar
{
	[Header("HealthChunks")]
	[SerializeField]
	protected List<Animation> m_HealthChunks;

	protected int m_NumberOfChunks;

	[Header("Defines")]
	private string m_aniForChunkActive = "Filled";

	private string m_aniForChunkInactive = "Empty";

	private string m_aniForChunkLost = "Destroy";

	private const int MinimizedChunks = 10;

	private const float MinimizedGemScale = 1.2f;

	private static readonly Color FillColor = new Color32(222, 16, 0, 255);

	private static readonly Color FillShineColor = new Color32(255, 84, 60, 255);

	private static readonly Color TrackColor = new Color32(150, 75, 0, 255);

	// the gems shown in the current style (lost from the end, like the original list)
	private List<Animation> m_Chunks;

	private int m_AppliedStyle = -1;

	private Transform m_SegmentParent;

	private UIGrid m_Grid;

	private Vector3 m_SegmentParentPosition;

	private UISprite m_FillTrack;

	private UISprite m_Fill;

	private UISprite m_FillShine;

	private void Awake()
	{
		m_Chunks = new List<Animation>(m_HealthChunks);
		m_NumberOfChunks = m_Chunks.Count;
		if (m_HealthChunks.Count > 0 && m_HealthChunks[0] != null)
		{
			m_SegmentParent = m_HealthChunks[0].transform.parent;
			m_Grid = m_SegmentParent != null ? m_SegmentParent.GetComponent<UIGrid>() : null;
			m_SegmentParentPosition = m_SegmentParent != null ? m_SegmentParent.localPosition : Vector3.zero;
		}
		if (GetComponent<HealthBarHider>() == null)
		{
			gameObject.AddComponent<HealthBarHider>();
		}
	}

	protected override void OnEnable()
	{
		base.OnEnable();
		HealthBarStyle.Changed += OnStyleChanged;
		ApplyStyle();
	}

	protected override void OnDisable()
	{
		base.OnDisable();
		HealthBarStyle.Changed -= OnStyleChanged;
	}

	private void OnStyleChanged()
	{
		ApplyStyle();
		if (m_Model != null)
		{
			ShowHealth(m_Model.ModifiedHealth, m_Model.CurrentHealth);
		}
	}

	private bool UsesFill
	{
		get { return m_AppliedStyle == (int)HealthBarStyle.Style.NoChunks; }
	}

	private void ApplyStyle()
	{
		var style = HealthBarStyle.Current;
		if ((int)style == m_AppliedStyle || m_SegmentParent == null)
		{
			return;
		}
		m_AppliedStyle = (int)style;
		var count = style == HealthBarStyle.Style.Minimized ? Mathf.Min(MinimizedChunks, m_HealthChunks.Count) : m_HealthChunks.Count;
		m_Chunks = m_HealthChunks.GetRange(0, count);
		m_NumberOfChunks = count;
		for (var i = 0; i < m_HealthChunks.Count; i++)
		{
			var gem = m_HealthChunks[i];
			gem.gameObject.SetActive(i < count);
			gem.transform.localScale = Vector3.one * (style == HealthBarStyle.Style.Minimized ? MinimizedGemScale : 1f);
		}
		var cellHeight = m_Grid != null ? m_Grid.cellHeight : 0f;
		m_SegmentParent.localPosition = m_SegmentParentPosition + (style == HealthBarStyle.Style.Minimized ? new Vector3(0f, -cellHeight / 2f, 0f) : Vector3.zero);
		if (m_Grid != null)
		{
			m_Grid.Reposition();
		}
		var fill = style == HealthBarStyle.Style.NoChunks;
		m_SegmentParent.gameObject.SetActive(!fill);
		if (fill)
		{
			EnsureFill();
		}
		SetFillVisible(fill);
	}

	// One red bar over the gems' area: from the first gem's left edge to the last gem's right edge, both rows high.
	private void EnsureFill()
	{
		if (m_Fill != null || m_HealthChunks.Count == 0)
		{
			return;
		}
		var gemSprite = m_HealthChunks[0].GetComponentInChildren<UISprite>(true);
		if (gemSprite == null)
		{
			return;
		}
		var cellWidth = m_Grid != null ? m_Grid.cellWidth : 10f;
		var cellHeight = m_Grid != null ? m_Grid.cellHeight : 10f;
		var perLine = m_Grid != null && m_Grid.maxPerLine > 0 ? m_Grid.maxPerLine : m_HealthChunks.Count;
		var rows = Mathf.CeilToInt(m_HealthChunks.Count / (float)perLine);
		var gem = gemSprite.width;
		var width = Mathf.RoundToInt(cellWidth * (perLine - 1) + gem);
		var height = Mathf.RoundToInt(cellHeight * (rows - 1) + gem);
		// the grid is top-left pivoted at the parent's position: gem 1's centre sits there
		var left = m_SegmentParentPosition.x - gem / 2f;
		var top = m_SegmentParentPosition.y + gem / 2f;
		var centre = new Vector3(left + width / 2f, top - height / 2f, m_SegmentParentPosition.z);
		var parent = m_SegmentParent.parent;
		m_FillTrack = MakeFillSprite("HealthFill_Track", parent, gemSprite, centre, width, height, TrackColor, 0);
		m_Fill = MakeFillSprite("HealthFill", parent, gemSprite, centre, width, height, FillColor, 1);
		var shineHeight = Mathf.Max(2, height / 3);
		m_FillShine = MakeFillSprite("HealthFill_Shine", parent, gemSprite, centre + new Vector3(0f, (height - shineHeight) / 2f - 1f, 0f), width, shineHeight, FillShineColor, 2);
	}

	private static UISprite MakeFillSprite(string name, Transform parent, UISprite template, Vector3 position, int width, int height, Color color, int depthOffset)
	{
		var go = new GameObject(name);
		go.layer = template.gameObject.layer;
		go.transform.parent = parent;
		go.transform.localPosition = position;
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;
		var sprite = go.AddComponent<UISprite>();
		sprite.atlas = template.atlas;
		sprite.spriteName = "Fill";
		sprite.type = UIBasicSprite.Type.Filled;
		sprite.fillDirection = UIBasicSprite.FillDirection.Horizontal;
		sprite.width = width;
		sprite.height = height;
		sprite.color = color;
		sprite.depth = template.depth + depthOffset;
		return sprite;
	}

	private void SetFillVisible(bool visible)
	{
		foreach (var sprite in new[] { m_FillTrack, m_Fill, m_FillShine })
		{
			if (sprite != null)
			{
				sprite.gameObject.SetActive(visible);
			}
		}
	}

	private void SetFillAmount(float amount)
	{
		if (m_Fill != null)
		{
			m_Fill.fillAmount = amount;
		}
		if (m_FillShine != null)
		{
			m_FillShine.fillAmount = amount;
		}
	}

	// Gems (or the fill) for health out of maxHealth, without animation.
	private void ShowHealth(float maxHealth, float health)
	{
		if (UsesFill)
		{
			SetFillAmount(maxHealth > 0f ? Mathf.Clamp01(health / maxHealth) : 0f);
			return;
		}
		var gone = ChunksGone(maxHealth, health);
		for (var i = 0; i < m_NumberOfChunks; i++)
		{
			m_Chunks[m_NumberOfChunks - 1 - i].gameObject.PlayAnimationOrAnimatorState(i < gone ? m_aniForChunkInactive : m_aniForChunkActive);
		}
	}

	private int ChunksGone(float maxHealth, float health)
	{
		if (maxHealth <= 0f || m_NumberOfChunks <= 0)
		{
			return 0;
		}
		return (int)((maxHealth - health) / (maxHealth / (float)m_NumberOfChunks));
	}

	public override void SetModel(ICombatant model)
	{
		m_Model = model;
		if (model == null)
		{
			return;
		}
		RegisterEventHandler();
		if (GetComponent<Animation>() != null)
		{
			GetComponent<Animation>().Play("HealthBar_Show");
		}
		ApplyStyle();
		ShowHealth(m_Model.ModifiedHealth, m_Model.CurrentHealth);
		if (model is BossCombatant && m_BossLevel != null)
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
	}

	protected override IEnumerator ChangeHealthBar(float maxHealth, float oldHealth, float newHealth)
	{
		ApplyStyle();
		if (oldHealth == newHealth)
		{
			ShowHealth(maxHealth, newHealth);
			yield break;
		}
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeForShowHealthBarChangeInSec);
		if (UsesFill)
		{
			var time = DIContainerLogic.GetPacingBalancing().TimeForFillHealthBarChangedInSec;
			var elapsed = 0f;
			while (elapsed < time)
			{
				elapsed += Time.deltaTime;
				var health = Mathf.Lerp(oldHealth, newHealth, Mathf.Clamp01(elapsed / time));
				SetFillAmount(maxHealth > 0f ? Mathf.Clamp01(health / maxHealth) : 0f);
				yield return null;
			}
			SetFillAmount(maxHealth > 0f ? Mathf.Clamp01(newHealth / maxHealth) : 0f);
		}
		else
		{
			var formerChunksGone = ChunksGone(maxHealth, oldHealth);
			var nrOfPlops = Mathf.Min(ChunksGone(maxHealth, newHealth), m_NumberOfChunks) - formerChunksGone;
			for (var j = 0; j < nrOfPlops; j++)
			{
				var cChunk = m_Chunks[m_NumberOfChunks - 1 - formerChunksGone - j];
				yield return new WaitForSeconds(0.5f * cChunk.gameObject.PlayAnimationOrAnimatorState(m_aniForChunkLost));
			}
		}
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeForSetCurrentHealthBarInSec);
		if (!m_Model.IsAlive)
		{
			StartCoroutine(RemoveHealthBar());
		}
		DIContainerInfrastructure.GetCurrentPlayer().Data.WorldBoss.LastDisplayedBossHealth = newHealth;
	}

	public override void UpdateHealth()
	{
		var worldBoss = DIContainerInfrastructure.GetCurrentPlayer().Data.WorldBoss;
		if (worldBoss.LastDisplayedBossHealth <= 0f)
		{
			worldBoss.LastDisplayedBossHealth = m_Model.CurrentHealth;
		}
		StartCoroutine(ChangeHealthBar(m_Model.ModifiedHealth, worldBoss.LastDisplayedBossHealth, m_Model.CurrentHealth));
	}

	protected override void OnHealthChanged(float oldHealth, float newHealth)
	{
		if (!GetComponent<Animation>().IsPlaying("HealthBar_Show") && base.gameObject.activeSelf)
		{
			var worldBoss = DIContainerInfrastructure.GetCurrentPlayer().Data.WorldBoss;
			if (worldBoss.LastDisplayedBossHealth <= 0f)
			{
				worldBoss.LastDisplayedBossHealth = m_Model.CurrentHealth;
			}
			if (base.gameObject.activeSelf)
			{
				StartCoroutine(ChangeHealthBar(m_Model.ModifiedHealth, worldBoss.LastDisplayedBossHealth, m_Model.CurrentHealth));
			}
		}
	}

	public void SetHealthInstant()
	{
		if (m_Model == null)
		{
			return;
		}
		ApplyStyle();
		ShowHealth(m_Model.ModifiedHealth, m_Model.CurrentHealth);
		var worldBoss = DIContainerInfrastructure.GetCurrentPlayer().Data.WorldBoss;
		worldBoss.LastDisplayedBossHealth = m_Model.CurrentHealth;
	}
}
