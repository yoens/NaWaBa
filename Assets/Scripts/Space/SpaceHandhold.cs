using UnityEngine;

// A handhold on the station's outer wall (우주 3 우주 유영). The character holds it with its body
// at BodyPoint (set by the builder: out from the wall, clear of it). A checkpoint hold refills the
// air and is where running out of air returns to; the final hold is at the observatory hatch.
public class SpaceHandhold : MonoBehaviour
{
    [SerializeField] private Vector3 bodyOffset = new Vector3(0f, -1f, 0f);
    [SerializeField] private bool checkpoint;
    [SerializeField] private bool final;

    public void Configure(Vector3 localBody, bool isCheckpoint, bool isFinal)
    {
        bodyOffset = localBody;
        checkpoint = isCheckpoint;
        final = isFinal;
    }

    public Vector3 BodyPoint => transform.TransformPoint(bodyOffset);
    public bool Checkpoint => checkpoint;
    public bool Final => final;
}
