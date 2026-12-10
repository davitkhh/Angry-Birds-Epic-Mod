using System;
using System.Collections;
using System.Collections.Generic;
using SmoothMoves;
using UnityEngine;

public class AssetControllerWithBoneAnimationBase : MonoBehaviour
{
	public BoneAnimation m_BoneAnimation;

	public bool HasNoBoneAnimation { get; private set; }

	// Hurt state (set by the battle view from HP): while hurt, a request for clip X plays the rig's X_Hurt instead
	// whenever the rig has one. Names match ignoring case (Chuck's attack is "Action_attack_1_Hurt").
	public const string HurtSuffix = "_Hurt";

	public const string HitToHurtClip = "Hit_to_Hurt";

	// State-change clips: the clip X whose result flips the hurt state plays X_to_Hurt (going under the threshold,
	// e.g. Hit_to_Hurt) or X_Restored (healed back over it, e.g. Cheer_Restored) if the rig has it. "Whose result"
	// = X is on screen when the HP change lands, or X is the next clip played within TransitionWindow after it.
	public const string ToHurtSuffix = "_to_Hurt";

	public const string RestoredSuffix = "_Restored";

	public const float TransitionWindow = 1f;

	private bool m_Hurt;

	private Dictionary<string, string> m_ClipNames;

	private Dictionary<string, string> m_HurtVariants;

	private Dictionary<string, string> m_ToHurtVariants;

	private Dictionary<string, string> m_RestoredVariants;

	// Pending transition: set just before the SetHurt that flips the state, used up by the first clip that has a variant.
	private float m_TransitionTime = -1f;

	private bool m_TransitionToHurt;

	public bool IsHurt
	{
		get { return m_Hurt; }
	}

	private string m_IdleOverride;

	// While set (and the rig has the clip), every request for "Idle" plays this clip instead, e.g. King DJ walks in place
	// (Move_Loop) while charging (ChargeTurnAround). An Idle on screen is swapped right away, both ways.
	public string IdleOverride
	{
		get { return m_IdleOverride; }
		set
		{
			if (value == m_IdleOverride)
			{
				return;
			}
			var wasIdle = !HasNoBoneAnimation && m_BoneAnimation != null && IsPlayingAnimation("Idle");
			m_IdleOverride = value;
			if (wasIdle)
			{
				PlayAnimation("Idle");
			}
		}
	}

	// The next hurt-state flip comes from an HP change (damage -> X_to_Hurt, heal -> X_Restored). Call before SetHurt.
	public void MarkHurtTransition()
	{
		MarkTransition(true);
	}

	public void MarkRestoredTransition()
	{
		MarkTransition(false);
	}

	private void MarkTransition(bool toHurt)
	{
		m_TransitionTime = Time.time;
		m_TransitionToHurt = toHurt;
	}

	private bool TransitionPending
	{
		get
		{
			return m_TransitionTime >= 0f && Time.time - m_TransitionTime < TransitionWindow && m_TransitionToHurt == m_Hurt;
		}
	}

	// The pending transition's clip for request X (X_to_Hurt / X_Restored), or null.
	private string FindTransitionVariant(string animationName)
	{
		if (!TransitionPending || string.IsNullOrEmpty(animationName) || HasNoBoneAnimation || m_BoneAnimation == null)
		{
			return null;
		}
		CacheClipNames();
		string clip;
		var variants = m_TransitionToHurt ? m_ToHurtVariants : m_RestoredVariants;
		return variants.TryGetValue(animationName.ToLowerInvariant(), out clip) ? clip : null;
	}

	// Either state-change twin of X currently on screen, or null.
	private string PlayingTransitionVariant(string animationName)
	{
		if (string.IsNullOrEmpty(animationName) || HasNoBoneAnimation || m_BoneAnimation == null)
		{
			return null;
		}
		CacheClipNames();
		string clip;
		var key = animationName.ToLowerInvariant();
		if (m_ToHurtVariants.TryGetValue(key, out clip) && m_BoneAnimation.IsPlaying(clip))
		{
			return clip;
		}
		if (m_RestoredVariants.TryGetValue(key, out clip) && m_BoneAnimation.IsPlaying(clip))
		{
			return clip;
		}
		return null;
	}

	// Flips the hurt state. With a transition pending, the clip on screen that has a state-change twin is swapped to it
	// (then Idle); otherwise a base Idle (or its hurt twin) on screen is swapped to the new state's Idle.
	public virtual void SetHurt(bool hurt)
	{
		if (m_Hurt == hurt)
		{
			return;
		}
		var animated = !HasNoBoneAnimation && m_BoneAnimation != null;
		var wasIdle = animated && IsPlayingAnimation("Idle");
		string playingBase = null;
		if (animated && m_TransitionTime >= 0f && m_TransitionToHurt == hurt)
		{
			CacheClipNames();
			foreach (var key in (hurt ? m_ToHurtVariants : m_RestoredVariants).Keys)
			{
				var plain = FindClipName(key);
				var twin = FindClipName(key + HurtSuffix);
				if ((plain != null && m_BoneAnimation.IsPlaying(plain)) || (twin != null && m_BoneAnimation.IsPlaying(twin)))
				{
					playingBase = plain ?? key;
					break;
				}
			}
		}
		else if (m_TransitionToHurt != hurt)
		{
			m_TransitionTime = -1f;
		}
		m_Hurt = hurt;
		if (playingBase != null)
		{
			PlayAnimation(playingBase);
			PlayAnimationQueued("Idle");
		}
		else if (wasIdle && HasHurtVariant("Idle"))
		{
			PlayAnimation("Idle");
		}
	}

	// The rig's real name for a clip, matched ignoring case; null when the rig doesn't have it.
	public string FindClipName(string animationName)
	{
		if (string.IsNullOrEmpty(animationName) || HasNoBoneAnimation || m_BoneAnimation == null)
		{
			return null;
		}
		CacheClipNames();
		string name;
		return m_ClipNames.TryGetValue(animationName.ToLowerInvariant(), out name) ? name : null;
	}

	// The rig's clip a PlayAnimation(X) would play right now (pending X_to_Hurt / X_Restored, else X_Hurt while hurt,
	// else X) without using up the pending transition; null when the rig doesn't have it.
	public string PeekClip(string animationName)
	{
		if (string.IsNullOrEmpty(animationName) || HasNoBoneAnimation || m_BoneAnimation == null)
		{
			return null;
		}
		return FindClipName(FindTransitionVariant(animationName) ?? ResolveClip(animationName));
	}

	// How state-specific a clip is: 2 = X_to_Hurt / X_Restored, 1 = X_Hurt, 0 = plain.
	public static int ClipStateRank(string clip)
	{
		if (string.IsNullOrEmpty(clip))
		{
			return 0;
		}
		if (clip.EndsWith(ToHurtSuffix, StringComparison.OrdinalIgnoreCase) || clip.EndsWith(RestoredSuffix, StringComparison.OrdinalIgnoreCase))
		{
			return 2;
		}
		return clip.EndsWith(HurtSuffix, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
	}

	public bool HasHurtVariant(string animationName)
	{
		if (string.IsNullOrEmpty(animationName) || HasNoBoneAnimation || m_BoneAnimation == null)
		{
			return false;
		}
		CacheClipNames();
		return m_HurtVariants.ContainsKey(animationName.ToLowerInvariant());
	}

	// The clip that actually plays for a request: X_to_Hurt / X_Restored for the first played clip after a state flip
	// (consumeTransition; queued clips and length lookups don't take it), X_Hurt while hurt (if the rig has it), else X.
	protected string ResolveClip(string animationName, bool consumeTransition = false)
	{
		if (m_IdleOverride != null && string.Equals(animationName, "Idle", StringComparison.OrdinalIgnoreCase) && FindClipName(m_IdleOverride) != null)
		{
			animationName = FindClipName(m_IdleOverride);
		}
		if (consumeTransition)
		{
			var transition = FindTransitionVariant(animationName);
			if (transition != null)
			{
				m_TransitionTime = -1f;
				return transition;
			}
		}
		if (!m_Hurt || string.IsNullOrEmpty(animationName) || HasNoBoneAnimation || m_BoneAnimation == null)
		{
			return animationName;
		}
		CacheClipNames();
		string hurt;
		return m_HurtVariants.TryGetValue(animationName.ToLowerInvariant(), out hurt) ? hurt : animationName;
	}

	private void CacheClipNames()
	{
		if (m_ClipNames != null)
		{
			return;
		}
		m_ClipNames = new Dictionary<string, string>();
		m_HurtVariants = new Dictionary<string, string>();
		m_ToHurtVariants = new Dictionary<string, string>();
		m_RestoredVariants = new Dictionary<string, string>();
		// The legacy Animation lookup is silent; SmoothMoves' clip indexer logs an error for unknown names.
		var clips = m_BoneAnimation.GetComponent<Animation>();
		if (clips == null)
		{
			return;
		}
		foreach (AnimationState state in clips)
		{
			if (state != null && !string.IsNullOrEmpty(state.name))
			{
				m_ClipNames[state.name.ToLowerInvariant()] = state.name;
			}
		}
		foreach (var name in m_ClipNames.Values)
		{
			if (name.Length > ToHurtSuffix.Length && name.EndsWith(ToHurtSuffix, StringComparison.OrdinalIgnoreCase))
			{
				m_ToHurtVariants[name.Substring(0, name.Length - ToHurtSuffix.Length).ToLowerInvariant()] = name;
			}
			else if (name.Length > RestoredSuffix.Length && name.EndsWith(RestoredSuffix, StringComparison.OrdinalIgnoreCase))
			{
				m_RestoredVariants[name.Substring(0, name.Length - RestoredSuffix.Length).ToLowerInvariant()] = name;
			}
			else if (name.Length > HurtSuffix.Length && name.EndsWith(HurtSuffix, StringComparison.OrdinalIgnoreCase))
			{
				m_HurtVariants[name.Substring(0, name.Length - HurtSuffix.Length).ToLowerInvariant()] = name;
			}
		}
	}

	private void Awake()
	{
		if (!m_BoneAnimation)
		{
			HasNoBoneAnimation = true;
			m_BoneAnimation = base.gameObject.AddComponent<ProxyBoneAnimation>();
		}
	}

	public IEnumerator WaitThenPlayAnimation(string animationNameToStop, string animationName, float waitTime)
	{
		yield return new WaitForSeconds(waitTime);
		if (HasNoBoneAnimation)
		{
			base.gameObject.PlayAnimationOrAnimatorState(animationName);
			yield break;
		}
		StopAnimation(animationNameToStop);
		PlayAnimation(animationName);
	}

	public IEnumerator PlayAnimationAndWaitForFinish(string animationName)
	{
		if (HasNoBoneAnimation)
		{
			yield return new WaitForSeconds(base.gameObject.PlayAnimationOrAnimatorState(animationName));
			yield break;
		}
		PlayAnimation(animationName);
		yield return new WaitForSeconds(GetAnimationLength(animationName));
	}

	public void PlayAnimationForTime(string animationName, string animationToContinue, float time)
	{
		if (HasNoBoneAnimation)
		{
			base.gameObject.PlayAnimationOrAnimatorState(animationName);
			StartCoroutine(WaitThenPlayAnimation(animationName, animationToContinue, time));
		}
		else
		{
			PlayAnimation(animationName);
			StartCoroutine(WaitThenPlayAnimation(animationName, animationToContinue, time));
		}
	}

	public void PlayAnimationsQueued(List<string> animationNames)
	{
		if (HasNoBoneAnimation)
		{
			gameObject.PlayAnimationOrAnimatorStateQueued(animationNames, this);
		}
		else
		{
			foreach (var requested in animationNames)
			{
				var animName = ResolveClip(requested);
				if (m_BoneAnimation != null && m_BoneAnimation[animName] != null)
				{
					m_BoneAnimation.PlayQueued(animName);
				}
			}
		}
	}
	
	public void PlayAnimationQueued(string animationName)
	{
		animationName = ResolveClip(animationName);
		try
		{
			if (HasNoBoneAnimation)
			{
				base.gameObject.PlayAnimationOrAnimatorStateQueued(new List<string> { animationName }, this);
			}
			else if (m_BoneAnimation != null && m_BoneAnimation[animationName] != null)
			{
				m_BoneAnimation.PlayQueued(animationName);
			}
			else
			{
				DebugLog.Error("Animation " + animationName + " not found!");
			}
		}
		catch (ArgumentOutOfRangeException)
		{
			DebugLog.Error("Animation " + animationName + " not found!");
		}
	}

	protected void StopAnimation(string animationName)
	{
		try
		{
			if (HasNoBoneAnimation)
			{
				base.gameObject.StopAnimationOrAnimatorState(animationName);
			}
			else if (m_BoneAnimation != null && m_BoneAnimation[animationName] != null)
			{
				m_BoneAnimation.Stop(animationName);
				foreach (var suffix in new[] { HurtSuffix, ToHurtSuffix, RestoredSuffix })
				{
					var variant = FindClipName(animationName + suffix);
					if (variant != null)
					{
						m_BoneAnimation.Stop(variant);
					}
				}
			}
			else
			{
				DebugLog.Error("Animation " + animationName + " not found!");
			}
		}
		catch (ArgumentOutOfRangeException)
		{
			DebugLog.Error("Animation " + animationName + " not found!");
		}
	}

	public bool IsPlayingAnimation(string animationName)
	{
		if (HasNoBoneAnimation)
		{
			return base.gameObject.IsAnimationOrAnimatorPlaying(animationName);
		}
		if (m_BoneAnimation != null)
		{
			// Either variant counts: a clip queued before the hurt state flipped is still "the" Idle.
			if (m_BoneAnimation.IsPlaying(animationName))
			{
				return true;
			}
			// The override stands in for Idle (Idle itself still counts, e.g. one queued before it was set).
			if (m_IdleOverride != null && string.Equals(animationName, "Idle", StringComparison.OrdinalIgnoreCase))
			{
				var stand = FindClipName(m_IdleOverride);
				if (stand != null && IsPlayingAnimation(stand))
				{
					return true;
				}
			}
			if (PlayingTransitionVariant(animationName) != null)
			{
				return true;
			}
			var hurt = FindClipName(animationName + HurtSuffix);
			return hurt != null && m_BoneAnimation.IsPlaying(hurt);
		}
		return false;
	}

	public bool HasAnimation(string animationName)
	{
		if (HasNoBoneAnimation)
		{
			return base.gameObject.GetAnimationOrAnimatorStateLength(animationName) > 0f;
		}
		if (m_BoneAnimation != null)
		{
			return m_BoneAnimation[animationName] != null;
		}
		return false;
	}

	public void PlayAnimation(string animationName)
	{
		animationName = ResolveClip(animationName, true);
		try
		{
			if (HasNoBoneAnimation)
			{
				base.gameObject.PlayAnimationOrAnimatorState(animationName);
			}
			else if (m_BoneAnimation != null && m_BoneAnimation[animationName] != null)
			{
				m_BoneAnimation.Play(animationName);
			}
			else
			{
				DebugLog.Error("Animation " + animationName + " not found!");
			}
		}
		catch (ArgumentOutOfRangeException)
		{
			DebugLog.Error("Animation " + animationName + " not found!");
		}
	}

	public float GetAnimationLength(string animationName)
	{
		// A state-change twin on screen (or about to be taken by the next play) is the length that counts.
		animationName = PlayingTransitionVariant(animationName) ?? FindTransitionVariant(animationName) ?? ResolveClip(animationName);
		try
		{
			if (HasNoBoneAnimation)
			{
				return base.gameObject.GetAnimationOrAnimatorStateLength(animationName);
			}
			var result = 0f;
			if (m_BoneAnimation != null && m_BoneAnimation[animationName] != null)
			{
				result = m_BoneAnimation[animationName].length;
			}
			return result;
		}
		catch (ArgumentOutOfRangeException)
		{
			DebugLog.Error("Animation " + animationName + " not found!");
			return 0f;
		}
	}
}
