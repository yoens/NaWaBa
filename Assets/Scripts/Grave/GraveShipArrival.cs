using UnityEngine;

// Frame the approach, the leap off the bow, and the return to the normal follow shot.
// Space (우주 1 잔해 지대, 2026-12-08 사용자 요청 "배가 다가오고 우주선이 나오는 연출"): the sky ship
// glides in through space with the explorer craft parked on its forward deck; the craft lifts off,
// swings down to the start of the lane, and the ship peels away. The character is hidden in the
// craft (SpaceCraftRide), so the craft is what flies.
[DefaultExecutionOrder(500)]
public sealed class GraveShipArrival : MonoBehaviour
{
    private const float Duration = 6f;
    internal const int LastFrame = 121;
    private static string requestedScene;
    private RiverStageController river;
    private bool city, space;
    private SpaceCraftRide craft;
    private ClimbCameraController follow;
    private Transform ship;
    private Rigidbody passenger;
    private ClimbActorController actor;
    private Vector3 start;
    private Quaternion heading;
    private float elapsed;
    private float remoteTime = -1f;
    private float feetOffset;
    private bool ownsActor, landed, launched;

    internal int Frame => 1 + Mathf.RoundToInt(elapsed * 20f);
    internal static void RequestFromMap(string scene) =>
        requestedScene = scene is "Stage_Dodge" or "Stage_Grave" or "Stage_River" or "Stage_CityStreets" or "Stage_Debris"
            ? scene : null;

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
        shot.space = actor.gameObject.scene.name == "Stage_Debris";
        shot.passenger = actor.GetComponent<Rigidbody>();
        shot.start = actor.transform.position;
        shot.heading = Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f);
        Collider collider = actor.GetComponent<Collider>();
        shot.feetOffset = collider != null && collider.enabled ? shot.start.y - collider.bounds.min.y : 0f;
        shot.ship = Instantiate(prefab).transform;
        shot.ship.localScale = Vector3.one * 0.24f;
        DeckTreasures.Attach(shot.ship);
        var lantern = new GameObject("Bow lantern").AddComponent<Light>();
        lantern.transform.SetParent(shot.ship, false);
        lantern.transform.localPosition = new Vector3(8f, 16f, 32f);
        lantern.type = LightType.Point;
        lantern.color = new Color(1f, 0.8f, 0.53f);
        lantern.range = 12f;
        lantern.intensity = 3f;
        if (shot.space)
        {
            // The space view keeps the camera turned down the lane: end the shot there.
            camera.Yaw = shot.heading.eulerAngles.y;
            shot.craft = FindFirstObjectByType<SpaceCraftRide>();
            if (host && shot.craft != null) shot.craft.HeldByShot = true;
        }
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
        if (space)
        {
            SpaceFrame();
            return;
        }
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

    // Where the forward deck is on the ship (ship space, the prefab's 0.24 scale included) and how
    // high the character sits above it so the craft rests on the planks.
    private static readonly Vector3 DeckOnShip = new Vector3(8f, 5.6f, 28f) * 0.24f;
    private const float CraftSeat = 0.8f;

    private void SpaceFrame()
    {
        // Lane frame: start = the craft's place at the lane start, +Z = down the lane.
        float approach = Ease(0f, 2.9f);
        float lift = Ease(2.9f, 4.7f);
        float departure = Ease(3.6f, Duration);
        Vector3 berth = new Vector3(-4f, 6f, -12f);
        Vector3 incoming = new Vector3(-16f, 15f, -62f);
        Vector3 shipAt = Vector3.Lerp(incoming, berth, approach) + new Vector3(-24f, 14f, 12f) * departure;
        // A slow sway while it glides in, settling at the berth.
        float sway = (1f - approach) * 6f;
        Quaternion shipTurn = Quaternion.Euler(0f, -40f * departure, sway * Mathf.Sin(elapsed * 1.3f));
        ship.SetPositionAndRotation(start + heading * shipAt, heading * shipTurn);

        Vector3 deckNow = shipAt + shipTurn * DeckOnShip + Vector3.up * CraftSeat;
        Vector3 rider;
        if (lift <= 0f) rider = deckNow;
        else
        {
            // Off the deck: up and forward, then a curve down to the start of the lane.
            Vector3 p0 = berth + DeckOnShip + Vector3.up * CraftSeat;
            Vector3 p1 = p0 + new Vector3(0f, 2.5f, 6f);
            Vector3 p2 = new Vector3(0f, 1.5f, -7f);
            rider = Bezier(p0, p1, p2, Vector3.zero, lift);
        }
        if (!launched && elapsed >= 2.9f)
        {
            launched = true;
            NaWaBaAudio.PlayAt(NaWaBaSfx.Push, start + heading * rider);
        }

        Vector3 position = start + heading * rider;
        if (ownsActor)
        {
            actor.transform.SetPositionAndRotation(position, heading);
            if (passenger != null)
            {
                passenger.position = position;
                passenger.rotation = heading;
            }
            actor.ScriptedVelocity = Vector3.zero;
            actor.ScriptedGrounded = true;
            if (craft != null) craft.Follow();
        }

        // Camera: off the ship's starboard side watching it come in, then onto the craft, then the
        // usual view behind it.
        Vector3 shipCentre = start + heading * (shipAt + Vector3.up * 2f);
        float onCraft = Ease(2.4f, 3.8f);
        Vector3 eye = start + heading * Vector3.Lerp(new Vector3(14f, 7f, -2f), rider + new Vector3(6f, 2.5f, -8f), onCraft);
        Vector3 focus = Vector3.Lerp(shipCentre, position + Vector3.up * 0.4f, onCraft);
        Quaternion rotation = Quaternion.LookRotation(focus - eye);
        follow.enabled = false;
        follow.GetFollowPose(out Vector3 followEye, out Quaternion followRotation);
        float blend = Ease(4.6f, Duration);
        Vector3 pivot = position + Vector3.up * 0.8f;
        transform.SetPositionAndRotation(pivot + Vector3.Slerp(eye - pivot, followEye - pivot, blend),
            Quaternion.Slerp(rotation, followRotation, blend));
    }

    private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        float u = 1f - t;
        return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
    }

    private float Ease(float from, float to) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, elapsed));

    internal void EndShot()
    {
        enabled = false;
        if (craft != null) craft.HeldByShot = false;
        if (ownsActor && passenger != null)
        {
            if (space) actor.transform.SetPositionAndRotation(start, heading);
            passenger.position = start;
            actor.ScriptedVelocity = null;
            actor.ScriptedGrounded = true;
        }
        if (follow != null) follow.enabled = river == null;
        if (ship != null) Destroy(ship.gameObject);
        Destroy(this);
    }
}
