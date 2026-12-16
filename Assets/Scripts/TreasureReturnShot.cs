using UnityEngine;

// The character carries each treasure from its discovery site to the collection on the foredeck.
// The ship is the lobby ship baked for the arrival shot (Resources/GraveArrivalShip, 0.24 scale).
// The host drives the shot (Advance) and moves the real character, so the web video and the
// runner_state carry it. Game players' PCs replay the host's frame number (KeepVisualSync) and
// place the character they draw themselves: every pose comes from the frame number alone.
[DefaultExecutionOrder(500)]
public sealed class TreasureReturnShot : MonoBehaviour
{
    public const float Duration = 11f;
    internal const int LastFrame = 1 + (int)(Duration * 20f);

    // Timeline (seconds).
    private const float LiftStart = 0.45f, LiftEnd = 1.3f;
    private const float FadeOutStart = 1.3f, SkyStart = 1.9f, FadeInStart = 2.2f, FadeInEnd = 2.9f;
    private const float WalkStart = 2.5f, WalkEnd = 4.9f, PutStart = 5.0f, PutEnd = 5.7f;
    private const float HopStart = 5.9f, HopEnd = 6.45f, SailStart = 6.3f, WideEnd = 8.8f;
    private const float BannerStart = 6.7f;

    private const float SkyHeight = 140f;      // above the chest: far beyond the castle's far clip
    private const float ShipScale = 0.24f;     // the same size as the arrival shot
    private const float CarryScale = 0.55f;    // the chest over the head
    private const float DeckScale = 0.7f;      // the chest set down on the deck
    private const float HopHeight = 0.55f;

    // Ship space in lobby metres (scaled by ShipScale): the forward deck is 5.6 m above the main
    // deck; the arrival shot's berth spot is (8, 5.6, 28), the SET SAIL pad (0, 5.6, 22.4).
    private static readonly Vector3 WalkFrom = new Vector3(9f, 5.6f, 29f);
    private Vector3 cargoSlot;

    private TreasureChestFx treasure;
    private Transform chest, ship;
    private ClimbActorController actor;
    private Rigidbody body;
    private ClimbCameraController follow;
    private Light glow;
    private bool host, inSky, setDown, wideLocked;
    private bool leaveCave;
    private float elapsed, remoteTime = -1f;
    private float feetOffset, headTop;
    private Vector3 chestHome, chestScale, castleFeet, startEye, wideEye;
    private Quaternion chestHomeRotation, startRotation, heading;

    internal int Frame => 1 + Mathf.RoundToInt(elapsed * 20f);
    internal bool Done => elapsed >= Duration;

    // host = true: this PC moves the real character (the host). false: a game player's PC.
    internal static TreasureReturnShot Begin(ClimbCameraController camera, ClimbActorController actor,
        TreasureChestFx treasure, bool host, bool leaveCave = false)
    {
        GameObject prefab = Resources.Load<GameObject>("GraveArrivalShip");
        if (prefab == null || camera == null || actor == null || treasure == null || treasure.Chest == null)
            return null;
        var shot = camera.gameObject.AddComponent<TreasureReturnShot>();
        shot.leaveCave = leaveCave;
        shot.Setup(camera, actor, treasure, host, prefab);
        return shot;
    }

    private void Setup(ClimbCameraController camera, ClimbActorController who, TreasureChestFx fx, bool isHost,
        GameObject prefab)
    {
        follow = camera;
        actor = who;
        host = isHost;
        treasure = fx;
        chest = fx.Chest;
        body = actor.GetComponent<Rigidbody>();
        heading = Quaternion.Euler(0f, fx.transform.eulerAngles.y, 0f);
        chestHome = chest.position;
        chestHomeRotation = chest.rotation;
        chestScale = chest.localScale;
        startEye = camera.transform.position;
        startRotation = camera.transform.rotation;
        castleFeet = Carrier != null ? Carrier.position : actor.transform.position;

        Collider collider = actor.GetComponent<Collider>();
        feetOffset = collider != null && collider.enabled ? actor.transform.position.y - collider.bounds.min.y : 0f;
        float top = float.MinValue;
        foreach (Renderer r in actor.GetComponentsInChildren<Renderer>())
            if (r.enabled && r.gameObject.activeInHierarchy) top = Mathf.Max(top, r.bounds.max.y);
        headTop = top - actor.transform.position.y;
        if (headTop < 0.4f || headTop > 4f) headTop = 1.1f - feetOffset;

        // Carried through walls and the character: no collisions for the chest any more.
        foreach (Collider c in chest.GetComponentsInChildren<Collider>()) c.enabled = false;
        fx.Collect();

        ship = Instantiate(prefab).transform;
        ship.name = "Treasure Return Ship";
        ship.localScale = Vector3.one * ShipScale;
        int region = NaWaBaStageList.Instance != null ? NaWaBaStageList.Instance.RegionOf(fx.gameObject.scene.name) : 0;
        cargoSlot = DeckTreasures.Slot(region);
        DeckTreasures.Display(ship, DeckTreasures.VisibleMask, region);
        ship.gameObject.SetActive(false);

        if (host)
        {
            actor.ScriptedVelocity = Vector3.zero;
            actor.ScriptedGrounded = true;
        }
    }

    // The character this PC shows: the host's own; on a game player's PC the drawn runner (or its
    // own character while it is the runner).
    private Transform Carrier
    {
        get
        {
            if (host) return actor.transform;
            RunnerView view = RunnerView.Instance;
            if (view != null && !view.Hidden && view.Avatar != null) return view.Avatar;
            return actor != null ? actor.transform : null;
        }
    }

    // Host: returns true when the shot is over (or skipped).
    internal bool Advance(float dt)
    {
        elapsed = Mathf.Min(Duration, elapsed + dt);
        if (elapsed > 0.5f && elapsed < Duration && StageIntroCamera.SkipPressed()) elapsed = Duration;
        return elapsed >= Duration;
    }

    // Game player's PC: the host's frame.
    internal void ShowFrame(int frame)
    {
        float time = (frame - 1) / 20f;
        if (remoteTime < 0f || time - elapsed > 1f) elapsed = time;
        remoteTime = time;
    }

    private void LateUpdate()
    {
        if (!host && remoteTime >= 0f) elapsed = Mathf.MoveTowards(elapsed, remoteTime, Time.deltaTime * 1.2f);
        follow.enabled = false;
        if (elapsed < SkyStart) CastleFrame(elapsed);
        else SkyFrame(elapsed);
    }

    // ---------- in the castle: lift the chest ----------

    private void CastleFrame(float t)
    {
        Transform carrier = Carrier;
        Vector3 feet = carrier != null ? carrier.position : castleFeet;
        Vector3 toChest = chestHome - feet;
        toChest.y = 0f;
        Vector3 facing = toChest.sqrMagnitude > 0.01f ? toChest.normalized : heading * Vector3.forward;

        if (host)
        {
            Quaternion turn = Quaternion.Slerp(actor.transform.rotation, Quaternion.LookRotation(facing),
                1f - Mathf.Exp(-10f * Time.deltaTime));
            Place(feet, turn, Vector3.zero, true);
        }

        // The chest rises out of its place and comes over the character's head.
        float lift = Ease(LiftStart, LiftEnd, t);
        Vector3 hold = feet + Vector3.up * (headTop + 0.05f);
        Vector3 mid = Vector3.Lerp(chestHome, hold, 0.5f) + Vector3.up * 0.9f;
        chest.position = Quadratic(chestHome, mid, hold, lift);
        chest.rotation = Quaternion.Slerp(chestHomeRotation, Quaternion.LookRotation(facing), lift);
        chest.localScale = chestScale * Mathf.Lerp(1f, CarryScale, lift);

        // Camera: from the play view round to the character's front, looking up at the chest.
        Vector3 right = Vector3.Cross(Vector3.up, facing);
        Vector3 focus = feet + Vector3.up * (headTop * 0.85f);
        Vector3 eye = feet + facing * 2.3f + right * 0.9f + Vector3.up * (headTop + 0.35f);
        eye = KeepClear(focus, eye);
        Quaternion look = Quaternion.LookRotation(focus + Vector3.up * 0.3f - eye);
        float blend = Ease(0f, 0.9f, t);
        transform.SetPositionAndRotation(Vector3.Lerp(startEye, eye, blend), Quaternion.Slerp(startRotation, look, blend));
    }

    // The castle walls stay between: pull the camera in front of what it would be behind.
    private static Vector3 KeepClear(Vector3 focus, Vector3 eye)
    {
        Vector3 toEye = eye - focus;
        float distance = toEye.magnitude;
        if (distance < 0.01f) return eye;
        int mask = LayerMask.GetMask("Default", "Ground");
        if (Physics.SphereCast(focus, 0.25f, toEye / distance, out RaycastHit hit, distance, mask,
                QueryTriggerInteraction.Ignore))
            return focus + toEye / distance * Mathf.Max(0.3f, hit.distance - 0.1f);
        return eye;
    }

    // ---------- on the sky ship: carry, set down, sail off ----------

    private Vector3 ShipPosition(float t)
    {
        float sail = Mathf.Max(0f, t - SailStart);
        float drift = 1.1f * (t - SkyStart) + 0.95f * sail * sail;
        float rise = 0.18f * sail * sail + Mathf.Sin(t * 1.1f) * 0.25f;
        return chestHome + Vector3.up * (SkyHeight + rise) + heading * (Vector3.forward * drift);
    }

    private Quaternion ShipRotation(float t)
    {
        float sail = Ease(SailStart, Duration, t);
        return heading * Quaternion.Euler(-3f * sail, 8f * sail, Mathf.Sin(t * 0.9f) * 1.6f);
    }

    private Vector3 OnShip(Vector3 local) => ship.TransformPoint(local);

    private void SkyFrame(float t)
    {
        if (!inSky)
        {
            inSky = true;
            ship.gameObject.SetActive(true);
            if (leaveCave)
            {
                RenderSettings.fog = false;
                GetComponent<Camera>().clearFlags = CameraClearFlags.Skybox;
            }
            EnsureDaylight();
        }
        ship.SetPositionAndRotation(ShipPosition(t), ShipRotation(t));

        // The character walks from the rail to the middle of the forward deck.
        float walk = Ease(WalkStart, WalkEnd, t);
        Vector3 stop = new Vector3(cargoSlot.x, WalkFrom.y, cargoSlot.z + 3.3f);
        Vector3 local = Vector3.Lerp(WalkFrom, stop, walk);
        Vector3 walkDir = ship.rotation * (stop - WalkFrom);
        walkDir.y = 0f;
        walkDir.Normalize();
        Quaternion facing = Quaternion.Slerp(Quaternion.LookRotation(walkDir),
            ship.rotation * Quaternion.LookRotation(Vector3.back), Ease(WalkEnd - 0.35f, PutStart, t));

        float hopK = Mathf.InverseLerp(HopStart, HopEnd, t);
        bool hopping = hopK > 0f && hopK < 1f;
        float hop = hopping ? 4f * hopK * (1f - hopK) * HopHeight : 0f;
        Vector3 feet = OnShip(local) + Vector3.up * (feetOffset + hop);

        if (host)
        {
            float pathLength = (stop - WalkFrom).magnitude * ShipScale;
            float speed = pathLength * (Ease(WalkStart, WalkEnd, t + 0.02f) - Ease(WalkStart, WalkEnd, t - 0.02f)) / 0.04f;
            float rise = hopping ? 4f * HopHeight * (1f - 2f * hopK) / (HopEnd - HopStart) : 0f;
            Place(feet, facing, walkDir * speed + Vector3.up * rise, !hopping);
        }
        else
        {
            Transform carrier = Carrier;
            if (carrier != null) carrier.SetPositionAndRotation(feet, facing);
        }

        // The chest: over the head, then down onto the deck in front, where it rides with the ship.
        Vector3 hold = feet + Vector3.up * (headTop + 0.05f);
        Vector3 deckSpot = OnShip(cargoSlot);
        float put = Ease(PutStart, PutEnd, t);
        Vector3 mid = Vector3.Lerp(hold, deckSpot, 0.5f) + Vector3.up * 0.35f;
        chest.position = Quadratic(hold, mid, deckSpot, put);
        chest.rotation = facing;
        chest.localScale = chestScale * Mathf.Lerp(CarryScale, DeckScale, put);
        if (!setDown && t >= PutEnd)
        {
            setDown = true;
            NaWaBaAudio.Cue("Chest_Deck_Thud", deckSpot);
        }
        Glow(deckSpot, Ease(PutEnd, PutEnd + 0.7f, t));

        // Camera: in front of the character on the deck, then pulled back and left behind while
        // the ship sails away.
        Vector3 right = Vector3.Cross(Vector3.up, walkDir);
        Vector3 standAt = OnShip(stop);
        Vector3 closeEye = standAt + walkDir * 3.6f + right * 1.5f + Vector3.up * 1.5f;
        Vector3 closeFocus = Vector3.Lerp(feet + Vector3.up * 0.8f, deckSpot, 0.35f);
        Quaternion closeLook = Quaternion.LookRotation(closeFocus - closeEye);

        if (!wideLocked)
        {
            wideLocked = true;
            wideEye = ShipPosition(SailStart) + heading * new Vector3(-15f, 6.5f, -19f);
        }
        Vector3 shipMiddle = ShipPosition(t) + Vector3.up * 2.5f;
        Quaternion wideLook = Quaternion.LookRotation(shipMiddle - wideEye);
        float wide = Ease(SailStart, WideEnd, t);
        transform.SetPositionAndRotation(Vector3.Lerp(closeEye, wideEye, wide), Quaternion.Slerp(closeLook, wideLook, wide));
    }

    private void Place(Vector3 position, Quaternion rotation, Vector3 velocity, bool grounded)
    {
        actor.transform.SetPositionAndRotation(position, rotation);
        if (body != null)
        {
            body.position = position;
            body.rotation = rotation;
        }
        actor.ScriptedVelocity = velocity;
        actor.ScriptedGrounded = grounded;
    }

    private void Glow(Vector3 at, float k)
    {
        if (k <= 0f) return;
        if (glow == null)
        {
            glow = new GameObject("Treasure Glow (deck)").AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.82f, 0.4f);
            glow.range = 5f;
        }
        glow.transform.position = at + Vector3.up * 0.8f;
        glow.intensity = 3f * k * (1f + 0.12f * Mathf.Sin(Time.time * 5f));
    }

    // The castle has no sun of its own; up in the sky the ship needs one.
    private void EnsureDaylight()
    {
        foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (light.type == LightType.Directional && light.isActiveAndEnabled) return;
        var sun = new GameObject("Treasure Return Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.95f, 0.86f);
        sun.intensity = 1.2f;
        sun.shadows = LightShadows.Soft;
        sun.transform.rotation = heading * Quaternion.Euler(42f, -35f, 0f);
    }

    // ---------- screen ----------

    private void OnGUI()
    {
        NaWaBaGUI.Begin();
        GUI.depth = -50;
        float t = elapsed;
        float black = t < SkyStart ? Ease(FadeOutStart, SkyStart, t) : 1f - Ease(FadeInStart, FadeInEnd, t);
        if (black > 0.001f)
        {
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, black);
            GUI.DrawTexture(new Rect(0f, 0f, NaWaBaGUI.W, NaWaBaGUI.H), Texture2D.whiteTexture);
            GUI.color = old;
        }
        // The host's banner is relayed to game players' PCs already.
        if (host && t >= BannerStart && t < Duration)
            NaWaBaGUI.Banner("TREASURE ABOARD!", UITone.Accent, NaWaBaGUI.H * 0.16f);
    }

    private static Vector3 Quadratic(Vector3 a, Vector3 b, Vector3 c, float t)
    {
        float u = 1f - t;
        return u * u * a + 2f * u * t * b + t * t * c;
    }

    private static float Ease(float from, float to, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));
}
