using UnityEngine;

// The dock on the lake after the rapids (built by RiverRapidsBuilder, menu "NaWaBa/숲 급류 선착장
//만들기 (Stage_River)"). Its transform is where the boat comes to rest after a clear: position =
// the boat's place on the water, forward = the boat's heading (RiverStageController glides there).
// Move it in the scene to moor the boat elsewhere.
public class RiverDock : MonoBehaviour
{
    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.2f);
        Gizmos.DrawWireCube(transform.position + Vector3.up * 0.3f, new Vector3(1.6f, 0.6f, 3.6f));
        Gizmos.DrawLine(transform.position, transform.position + transform.forward * 3f);
    }
}
