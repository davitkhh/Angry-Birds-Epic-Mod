using System.Collections;
using System.Collections.Generic;
using ABH.GameDatas.Interfaces;
using UnityEngine;

public class CharacterSpeechBubble : MonoBehaviour
{
	public UILabel m_BubbleValue;

	public UISprite m_BubbleIcon;

	public UISprite m_BubbleTargetIcon;

	public GameObject m_BubbleTargetRoot;

	public Animation m_TimeAnimation;

	public Animation m_IdleAnimation;

	public UISprite m_ProgressBar;

	[SerializeField]
	private List<GameObject> m_ChargeProgressDivider = new List<GameObject>();

	[HideInInspector]
	public bool m_IsTargetedBubble;

	public bool m_ReverseFill;

	private int m_Duration;

	private int m_CurrentTurn;

	private Animator m_Animator;

	private Animation m_Animation;

	private void Awake()
	{
		m_Animator = GetComponent<Animator>();
		m_Animation = GetComponent<Animation>();
	}

	public void SetModel(ICharacter iCharacter)
	{
	}

	public void SetModel(ICombatant m_Model, string iconAssetId, int duration)
	{
		if (m_BubbleIcon && !string.IsNullOrEmpty(iconAssetId))
		{
			m_BubbleIcon.spriteName = iconAssetId;
		}
		m_Duration = duration;
		if (m_ProgressBar)
		{
			m_ProgressBar.fillAmount = !m_ReverseFill ? 0f : 1f;
		}
		else if (m_BubbleValue)
		{
			m_BubbleValue.text = duration.ToString("0");
		}
		for (var i = 0; i < m_ChargeProgressDivider.Count; i++)
		{
			if (i == duration - 2)
			{
				m_ChargeProgressDivider[i].SetActive(true);
			}
			else
			{
				m_ChargeProgressDivider[i].SetActive(false);
			}
		}
	}

	// Sets the charge bar to a charge in progress, turnsLeft of the bubble's duration still to go, without animating.
	public void SetChargeProgress(int turnsLeft)
	{
		if (m_ProgressBar)
		{
			m_ProgressBar.fillAmount = 1f - (float)turnsLeft / (float)m_Duration;
		}
	}

	// The prefab only has dividers for 2 and 3 segments (see SetModel); this adds them for longer charges.
	public void AddChargeDividers(int segments)
	{
		if (!m_ProgressBar || m_ChargeProgressDivider.Count == 0 || m_ChargeProgressDivider[0].transform.childCount == 0)
		{
			return;
		}
		var root = m_ChargeProgressDivider[0];
		var template = root.transform.GetChild(0);
		root.SetActive(true);
		var barWidth = m_ProgressBar.width;
		for (var i = 1; i < segments; i++)
		{
			var divider = i == 1 ? template : Object.Instantiate(template.gameObject, root.transform).transform;
			divider.localScale = template.localScale;
			divider.localPosition = new Vector3(barWidth * ((float)i / segments - 0.5f), template.localPosition.y, template.localPosition.z);
		}
	}

	// Mirrors the outer bubble sprites (Bubble_ChargeSkill body and its _Warning flash) in place, leaving the charge bar,
	// dividers and target icon untouched. None of the bubble animations key those transforms' scale.
	public void FlipOuterBubble()
	{
		foreach (var sprite in GetComponentsInChildren<UISprite>(true))
		{
			if (sprite.spriteName != null && sprite.spriteName.StartsWith("Bubble_ChargeSkill"))
			{
				var scale = sprite.transform.localScale;
				sprite.transform.localScale = new Vector3(0f - scale.x, scale.y, scale.z);
			}
		}
	}

	public void SetTargetIcon(string targetIconAssetId)
	{
		if (m_BubbleTargetIcon)
		{
			m_BubbleTargetIcon.spriteName = targetIconAssetId;
		}
	}

	public void UpdateBubbleTurnValue(int turnsLeft)
	{
		if (turnsLeft == 0)
		{
			return;
		}
		if (m_ProgressBar)
		{
			var fillAmount = m_ProgressBar.fillAmount;
			if (m_ReverseFill)
			{
				StartCoroutine(UpdateTimerAndWarnIfAlmostOver(turnsLeft <= 1, fillAmount, 0f + (float)turnsLeft / (float)m_Duration));
			}
			else
			{
				StartCoroutine(UpdateTimerAndWarnIfAlmostOver(turnsLeft <= 1, fillAmount, 1f - (float)turnsLeft / (float)m_Duration));
			}
		}
		else if (m_BubbleValue)
		{
			m_BubbleValue.text = turnsLeft.ToString();
			if (m_ReverseFill)
			{
				StartCoroutine(UpdateTimerAndWarnIfAlmostOver(turnsLeft <= 1, 0f, 0f + (float)turnsLeft / (float)m_Duration));
			}
			else
			{
				StartCoroutine(UpdateTimerAndWarnIfAlmostOver(turnsLeft <= 1, 0f, 1f - (float)turnsLeft / (float)m_Duration));
			}
		}
	}

	private IEnumerator UpdateTimerAndWarnIfAlmostOver(bool warn, float oldValue, float newValue)
	{
		yield return StartCoroutine(UpdateProgressBar(oldValue, newValue, UpdateTimer()));
		if (warn)
		{
			PlayTimerWarning();
		}
		else
		{
			m_TimeAnimation.Play("Bubble_Idle");
		}
	}

	private IEnumerator UpdateProgressBar(float oldValue, float newValue, float duration)
	{
		if (!m_ProgressBar)
		{
			yield return new WaitForSeconds(duration);
			yield break;
		}
		for (var timeLeft = duration; timeLeft > 0f; timeLeft -= Time.deltaTime)
		{
			yield return new WaitForEndOfFrame();
			m_ProgressBar.fillAmount = timeLeft / duration * oldValue + (1f - timeLeft / duration) * newValue;
		}
		m_ProgressBar.fillAmount = newValue;
	}

	public float PlayTimerWarning()
	{
		if (m_TimeAnimation != null && m_TimeAnimation["Bubble_TimerWarning"])
		{
			m_TimeAnimation.Play("Bubble_TimerWarning");
			return m_TimeAnimation["Bubble_TimerWarning"].length;
		}
		return 0f;
	}

	public float PlayEmotion()
	{
		return base.gameObject.PlayAnimationOrAnimatorState("Bubble_PlayEmotion");
	}

	public float ShowAndMinimize()
	{
		return base.gameObject.PlayAnimationOrAnimatorState("Bubble_ShowAndMinimize");
	}

	public float UpdateTimer()
	{
		return base.gameObject.PlayAnimationOrAnimatorState("Bubble_UpdateTimer");
	}

	public float UpdateSkill()
	{
		return base.gameObject.PlayAnimationOrAnimatorState("Bubble_UpdateSkill");
	}

	public float UseSkill()
	{
		if (m_ProgressBar)
		{
			var fillAmount = m_ProgressBar.fillAmount;
			StartCoroutine(UpdateTimerAndWarnIfAlmostOver(true, fillAmount, 1f));
		}
		var num = base.gameObject.PlayAnimationOrAnimatorState("Bubble_UseSkill");
		if (num == 0f)
		{
			num = base.gameObject.PlayAnimationOrAnimatorState("Bubble_Hide");
		}
		if (num == 0f)
		{
			num = m_Duration;
		}
		return num;
	}

	public void RemoveBubble()
	{
		if (m_TimeAnimation != null)
		{
			m_TimeAnimation.Stop();
		}
		StartCoroutine(RemoveAfterDelay(UseSkill()));
	}

	private IEnumerator RemoveAfterDelay(float delay)
	{
		yield return new WaitForSeconds(delay);
		Object.Destroy(base.gameObject);
	}

	private IEnumerator RemoveAfterAnimation()
	{
		var currLength = base.gameObject.GetAnimationOrAnimatorStateLength("Bubble_UseSkill");
		yield return new WaitForSeconds(currLength);
		Object.Destroy(base.gameObject);
	}

	public float Show()
	{
		return base.gameObject.PlayAnimationOrAnimatorState("Bubble_Show");
	}

	public float Hide()
	{
		return base.gameObject.PlayAnimationOrAnimatorState("Bubble_Hide");
	}

	public void DisableTargetIcon(bool disable)
	{
		m_BubbleTargetRoot.gameObject.SetActive(!disable);
	}
}
