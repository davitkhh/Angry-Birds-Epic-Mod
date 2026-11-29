using UnityEngine;

// Keeps a boss rig's always-on loop clips running (BossRigBuilder makes one Loop_<part> clip per old part that had its
// own looping legacy Animation: windmill, smoke, pipes...). Each loop sits on its own low layer under the main clips,
// which only key what the loops don't, so both play at once. SmoothMoves takes bone colors from the highest-layer clip
// only, which is why the main clips are on top. If something stops a loop, it resumes where it was. (No
// RequireComponent: a SmoothMoves build removes and re-adds the rig's Animation.)
public class BossRigLoops : MonoBehaviour
{
	public string[] m_Clips = new string[0];

	private Animation m_Animation;

	private float[] m_Times;

	private void OnEnable()
	{
		m_Animation = GetComponent<Animation>();
		if (m_Animation == null)
		{
			enabled = false;
			return;
		}
		if (m_Times == null || m_Times.Length != m_Clips.Length)
		{
			m_Times = new float[m_Clips.Length];
		}
		foreach (AnimationState state in m_Animation)
		{
			if (System.Array.IndexOf(m_Clips, state.name) < 0)
			{
				state.layer = m_Clips.Length;
			}
		}
		for (var i = 0; i < m_Clips.Length; i++)
		{
			Resume(i);
		}
	}

	private void Update()
	{
		for (var i = 0; i < m_Clips.Length; i++)
		{
			var state = m_Animation[m_Clips[i]];
			if (state == null)
			{
				continue;
			}
			if (m_Animation.IsPlaying(m_Clips[i]))
			{
				m_Times[i] = state.time;
			}
			else
			{
				Resume(i);
			}
		}
	}

	private void Resume(int i)
	{
		var state = m_Animation[m_Clips[i]];
		if (state == null)
		{
			return;
		}
		state.layer = i;
		state.wrapMode = WrapMode.Loop;
		state.weight = 1f;
		m_Animation.Play(m_Clips[i], PlayMode.StopSameLayer);
		// Raw SmoothMoves state time is in frames (speed = fps), so the saved time is restored in the same units.
		state.time = m_Times[i];
	}
}
