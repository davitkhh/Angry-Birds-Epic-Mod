using SmoothMoves;
using UnityEngine;

// Plays a hotspot effect from a SmoothMoves user trigger: a keyframe whose user trigger tag names an asset of the
// InstantiateAndTriggerParticleSystemByAnimation on this object or a parent (e.g. "FX_Smoke_Active" on the workshop
// rig). It is what a legacy clip's PlayAndInstantiateParticleSystem event did. FX_Smoke_Stop stops the smoke, FX_Smoke_Regular restores the usual one; other tags
// (sounds) are ignored.
[AddComponentMenu("Chimera/TriggerParticleSystemByBoneAnimation")]
[RequireComponent(typeof(BoneAnimation))]
public class TriggerParticleSystemByBoneAnimation : MonoBehaviour
{
	// Stops every FX_Smoke_* effect of the hotspot emitting (FX_Smoke_Active, FX_Smoke_Inactive, FX_Smoke_Intense).
	private const string SmokeStopTag = "FX_Smoke_Stop";

	private const string SmokePrefix = "FX_Smoke_";

	// Goes back to the hotspot's usual smoke: whichever of FX_Smoke_Active / FX_Smoke_Inactive the idle clips started
	// last (FX_Smoke_Active if neither has yet).
	private const string SmokeRegularTag = "FX_Smoke_Regular";

	private string m_RegularSmoke = "FX_Smoke_Active";

	private InstantiateAndTriggerParticleSystemByAnimation m_Spawner;

	private void Awake()
	{
		GetComponent<BoneAnimation>().RegisterUserTriggerDelegate(OnTriggerEventFired);
	}

	private void OnTriggerEventFired(UserTriggerEvent triggerEvent)
	{
		if (string.IsNullOrEmpty(triggerEvent.tag))
		{
			return;
		}
		if (m_Spawner == null)
		{
			m_Spawner = GetComponentInParent<InstantiateAndTriggerParticleSystemByAnimation>();
		}
		// TEMPORARY announce diagnostics.
		Debug.Log("[Announce] trigger " + triggerEvent.tag + " on " + (transform.parent != null ? transform.parent.name : name) + " spawner " + (m_Spawner != null) + " has " + (m_Spawner != null && m_Spawner.HasParticleSystem(triggerEvent.tag)));
		if (m_Spawner == null)
		{
			return;
		}
		if (triggerEvent.tag == SmokeStopTag)
		{
			m_Spawner.StopEmittingParticleSystems(SmokePrefix, null);
			return;
		}
		var tag = triggerEvent.tag;
		if (tag == SmokeRegularTag)
		{
			tag = m_RegularSmoke;
		}
		else if (tag == "FX_Smoke_Active" || tag == "FX_Smoke_Inactive")
		{
			m_RegularSmoke = tag;
		}
		if (m_Spawner.HasParticleSystem(tag))
		{
			// Smoke effects replace each other (FX_Smoke_Intense takes over from the idle smoke and back).
			if (tag.StartsWith(SmokePrefix))
			{
				m_Spawner.StopEmittingParticleSystems(SmokePrefix, tag);
			}
			m_Spawner.PlayAndInstantiateParticleSystem(tag);
		}
	}
}
