using System.Collections.Generic;
using SmoothMoves;
using UnityEngine;

// Control tags for boss SmoothMoves rigs (made by BossRigBuilder from the old Mecanim clips). Sits on the boss root; the
// rig is a child BoneAnimation. A user trigger tag is a ';' list of commands:
//   Show:<child> / Hide:<child>   SetActive on a direct child of the boss root (the FX objects the old clips toggled), or
//                                 on the BossRigAttachment with that key (objects riding on a bone, by their old path)
//   Call:<method>:<argument>      SendMessage on the boss root (old AnimationEvents, e.g. Call:PlaySound:<sound id>)
// Other tags (Impact, Projectile, Movement...) are skill triggers: the battle registers the skill on the BoneAnimation
// itself, so they're ignored here.
public class BossRigEvents : MonoBehaviour
{
	public BoneAnimation m_Rig;

	private readonly Dictionary<string, GameObject> m_Children = new Dictionary<string, GameObject>();

	// Start, not Awake: the rig's BoneAnimation (a child) must have run its own Awake first.
	private void Start()
	{
		if (m_Rig == null)
		{
			m_Rig = GetComponentInChildren<BoneAnimation>(true);
		}
		if (m_Rig != null)
		{
			m_Rig.RegisterUserTriggerDelegate(OnUserTrigger);
		}
	}

	private void OnDestroy()
	{
		if (m_Rig != null)
		{
			m_Rig.UnregisterUserTriggerDelegate(OnUserTrigger);
		}
	}

	public void OnUserTrigger(UserTriggerEvent triggerEvent)
	{
		if (string.IsNullOrEmpty(triggerEvent.tag) || (triggerEvent.tag.IndexOf(':') < 0))
		{
			return;
		}
		foreach (var command in triggerEvent.tag.Split(';'))
		{
			Run(command.Trim());
		}
	}

	private void Run(string command)
	{
		if (command.StartsWith("Show:") || command.StartsWith("Hide:"))
		{
			var child = FindChild(command.Substring(5));
			if (child != null)
			{
				child.SetActive(command[0] == 'S');
			}
		}
		else if (command.StartsWith("Call:"))
		{
			var rest = command.Substring(5);
			var colon = rest.IndexOf(':');
			var method = colon < 0 ? rest : rest.Substring(0, colon);
			if (colon < 0)
			{
				SendMessage(method, SendMessageOptions.DontRequireReceiver);
			}
			else
			{
				SendMessage(method, rest.Substring(colon + 1), SendMessageOptions.DontRequireReceiver);
			}
		}
	}

	private GameObject FindChild(string childName)
	{
		GameObject child;
		if (!m_Children.TryGetValue(childName, out child) || child == null)
		{
			var t = transform.Find(childName);
			child = t != null ? t.gameObject : null;
			if (child == null)
			{
				// Attachments riding on the rig's bones, by their old path (another rig's copies have the same keys).
				foreach (var attachment in GetComponentsInChildren<BossRigAttachment>(true))
				{
					if (attachment.m_Key == childName && attachment.GetComponentInParent<BoneAnimation>() == m_Rig)
					{
						child = attachment.gameObject;
						break;
					}
				}
			}
			m_Children[childName] = child;
		}
		return child;
	}
}
