using UnityEngine;

// An object of the old boss prefab kept as a plain GameObject on a SmoothMoves boss rig (BossRigBuilder): Hogrider's
// Portal and the orb/hand particle FX. It sits under the bone that replaced its own transform; the rig build lifts it
// off and puts it back (SmoothMovesRigRebuilder). BossRigEvents' Show:/Hide: find it by m_Key, its old path.
public class BossRigAttachment : MonoBehaviour
{
	public string m_Bone;

	public string m_Key;
}
