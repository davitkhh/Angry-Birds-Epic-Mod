using UnityEngine;

// Spins the Hex curse sigil (SkillFX_Curse_Hex) about its own Z. Lives on a child of the squashed "Ground"
// transform, so the flat sigil turns like a circle drawn on the floor. Kept out of the Start/Loop/End clips so the
// spin never jumps when the effect switches clip.
public class HexSigilSpin : MonoBehaviour
{
	public float m_DegreesPerSecond = 40f;

	private void Update()
	{
		transform.localRotation = Quaternion.Euler(0f, 0f, transform.localEulerAngles.z - m_DegreesPerSecond * Time.deltaTime);
	}
}
