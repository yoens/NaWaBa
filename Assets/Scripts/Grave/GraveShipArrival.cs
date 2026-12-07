using UnityEngine;

// Frame the approach, the leap off the bow, and the return to the normal follow shot.
[DefaultExecutionOrder(500)]
public sealed class GraveShipArrival : MonoBehaviour
{
    private const float Duration = 6f;
    internal const int LastFrame = 121;
    private static string requestedScene;
    private RiverStageController river;
    private bool city;
    private ClimbCameraController follow;
    private Transform ship;
    private Rigidbody passenger;
    private ClimbActorController actor;
    private Vector3 start;
    private Quaternion heading;
    private float elapsed;
    private float remoteTime = -1f;
    private float feetOffset;
    private bool ownsActor, landed;

    internal int Frame => 1 + Mathf.RoundToInt(elapsed * 20f);
    internal static void RequestFromMap(string scene) =>
        requestedScene = scene is "Stage_Dodge" or "Stage_Grave" or "Stage_River" or "Stage_CityStreets" ? scene : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRequest() => requestedScene = null;

    internal static bool ConsumeRequest(string scene)
    {
        if (requestedScene != scene) return false;
        requestedScene = null;
        return true;
    }

    internal static GraveShipArrival Begin(ClimbCameraController camera, ClimbActorController actor, bool host,
        RiverStageController river = null)
    {
        GameObject prefab = Resources.Load<GameObject>("GraveArrivalShip");
        if (prefab == null || camera == null || actor == null) return null;
        var shot = camera.gameObject.AddComponent<GraveShipArrival>();
        shot.follow = camera;
        shot.ownsActor = host;
        shot.actor = actor;
        shot.river = river;
        shot.city = actor.gameObject.scene.name == "Stage_CityStreets";
        shot.passenger = actor.GetComponent<Rigidbody>();
        shot.start = actor.transform.position;
        shot.heading = Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f);
        Collider collider = actor.GetComponent<Collider>();
        shot.feetOffset = collider != null && collider.enabled ? shot.start.y - collider.bounds.min.y : 0f;
        shot.ship = Instantiate(prefab).transform;
        shot.ship.localScale = Vector3.one * 0.24f;
        var lantern = new GameObject("Bow lantern").AddComponent<Light>();
        lantern.transform.SetParent(shot.ship, false);
        lantern.transform.localPosition = new Vector3(8f, 16f, 32f);
        lantern.type = LightType.Point;
        lantern.color = new Color(1f, 0.8f, 0.53f);
        lantern.range = 12f;
        lantern.intensity = 3f;
        // Do not move the actor before its Awake records the original respawn point.
        return shot;
    }

    internal bool Advance(float dt)
    {
        elapsed = Mathf.Min(Duration, elapsed + dt);
        return elapsed >= Duration || (elapsed > 0.3f && StageIntroCamera.SkipPressed());
    }

    internal void ShowFrame(int frame)
    {
        float time = (frame - 1) / 20f;
        if (remoteTime < 0f) elapsed = time;
        remoteTime = time;
    }

    private void LateUpdate()
    {
        if (!ownsActor) elapsed = Mathf.MoveTowards(elapsed, remoteTime, Time.deltaTime * 1.2f);
        float approach = Ease(0f, 2.8f);
        float leap = Mathf.InverseLerp(2.9f, 4.35f, elapsed);
        float departure = Ease(3.12f, Duration);
        // Approach the city crossroads above the roofs, clear of the street-end fog.
        Vector3 berth = city ? new Vector3(0f, 18f, -2f) : new Vector3(-4f, 8f, -5f);
        Vector3 incoming = city ? new Vector3(0f, 28f, -12f) : new Vector3(-12f, 14f, -28f);
        Vector3 deck = Vector3.Lerp(incoming, berth, approach);
        // The lobby's forward deck is 5.6 metres above its origin.
        Vector3 shipOffset = deck - new Vector3(8f, 5.6f, 28f) * 0.24f;
        shipOffset += new Vector3(-21f, 13f, 16f) * departure;
        ship.SetPositionAndRotation(start + heading * shipOffset,
            heading * Quaternion.Euler(0f, -38f * departure, 0f));

        Vector3 rider = Vector3.Lerp(deck + Vector3.up * feetOffset, Vector3.zero, leap);
        const float arcHeight = 3.5f;
        rider.y += 4f * leap * (1f - leap) * arcHeight;
        Vector3 position = start + heading * rider;
        if (ownsActor)
        {
            passenger.position = position;
            bool airborne = leap > 0f && leap < 1f;
            actor.ScriptedGrounded = !airborne;
            actor.ScriptedVelocity = airborne
                ? Vector3.up * (4f * arcHeight * (1f - 2f * leap) - berth.y - feetOffset) / 1.45f
                : Vector3.zero;
        }
        if (!landed && leap >= 1f)
        {
            landed = true;
            NaWaBaAudio.Play(NaWaBaSfx.Land);
        }

        float close = Ease(0.6f, 3.1f);
        Vector3 closeOffset = city ? new Vector3(2f, 3f, 4f) : new Vector3(5f, 3f, 6f);
        Vector3 offset = Vector3.Lerp(new Vector3(17f, 8f, 17f), closeOffset, close);
        Vector3 eye = position + heading * offset;
        Vector3 focus = position + heading * Vector3.Lerp(new Vector3(-2f, 1f, -4f), Vector3.up * 0.8f, close);
        Quaternion rotation = Quaternion.LookRotation(focus - eye);
        follow.enabled = false;
        Vector3 followEye;
        Quaternion followRotation;
        if (river != null) river.CameraPose(out followEye, out followRotation);
        else follow.GetFollowPose(out followEye, out followRotation);
        float blend = Ease(4.45f, Duration);
        Vector3 pivot = position + Vector3.up * 0.8f;
        transform.SetPositionAndRotation(pivot + Vector3.Slerp(eye - pivot, followEye - pivot, blend),
            Quaternion.Slerp(rotation, followRotation, blend));
    }

    private float Ease(float from, float to) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, elapsed));

    internal void EndShot()
    {
        enabled = false;
        if (ownsActor && passenger != null)
        {
            passenger.position = start;
            actor.ScriptedVelocity = null;
            actor.ScriptedGrounded = true;
        }
        if (follow != null) follow.enabled = river == null;
        if (ship != null) Destroy(ship.gameObject);
        Destroy(this);
    }
}
