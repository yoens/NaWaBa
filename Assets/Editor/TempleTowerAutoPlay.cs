using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

// Demo run of prototype B (watchtower temple): plays the scene and walks the character through
// the whole solution at watching speed, pressing E on a virtual keyboard like a player.
// Log and screenshots go to Temp/TowerPlay/. Starts from the menu, or once when
// Temp/TowerPlay.request exists at editor load.
[InitializeOnLoad]
public static class TempleTowerAutoPlay
{
    private const string ScenePath = "Assets/Scenes/Prototype/Proto_JungleTemple_B_Tower.unity";
    private const string VaultPath = "Assets/Scenes/Stage3/Stage_Vault.unity";
    private const string RequestFile = "Temp/TowerPlay.request";
    private const string OutDir = "Temp/TowerPlay";
    private const string RunKey = "NaWaBa.TowerAutoPlay";
    private const float Walk = 4.2f, Run = 6.5f;

    private static IEnumerator routine;
    private static float resumeAt;
    private static Keyboard keys;
    private static TempleTowerStage stage;
    private static TempleTowerView view;
    private static ClimbActorController actor;
    private static ClimbCameraController cam;
    private static Vector3 pos;          // local to the view
    private static float yaw;
    private static int shot;
    private static StreamWriter log;

    static TempleTowerAutoPlay()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
        // A request while playing (scripts reloaded mid-play): stop, then start fresh in edit mode.
        if (EditorApplication.isPlaying && File.Exists(RequestFile)) EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
        else if (EditorApplication.isPlaying && SessionState.GetBool(RunKey,false)) EditorApplication.delayCall += Begin;
        else if (!EditorApplication.isPlayingOrWillChangePlaymode && File.Exists(RequestFile))
        {
            File.Delete(RequestFile);
            EditorApplication.delayCall += Start;
        }
    }

    [MenuItem("NaWaBa/프로토타입/정글 신전 B 자동 플레이 (시연)")]
    private static void Start()
    {
        if (EditorApplication.isPlaying) { SessionState.SetBool(RunKey,true); Begin(); return; }
        // Temp/TowerPlay.vault: put the temple into Stage_Vault (forest 4) and play it there.
        bool vault = File.Exists("Temp/TowerPlay.vault");
        string path = vault ? VaultPath : ScenePath;
        var active = EditorSceneManager.GetActiveScene();
        if (active.path != path)
        {
            if (active.isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(path);
        }
        // Temp/TowerPlay.rebuild (or .vault): run the B builder first (no dialog; it saves the scene).
        if (vault || File.Exists("Temp/TowerPlay.rebuild"))
        {
            File.Delete("Temp/TowerPlay.rebuild"); File.Delete("Temp/TowerPlay.vault");
            var build = typeof(TempleTowerBuilder).GetMethod("Build",BindingFlags.Static | BindingFlags.NonPublic);
            build.Invoke(null,new object[]{ EditorSceneManager.GetActiveScene(),vault });
            Debug.Log(vault ? "[TowerAutoPlay] temple B put into Stage_Vault" : "[TowerAutoPlay] prototype B rebuilt");
        }
        SessionState.SetBool(RunKey,true);
        EditorApplication.EnterPlaymode();
    }

    private static void OnPlayMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(RunKey,false)) Begin();
        if (change == PlayModeStateChange.ExitingPlayMode) Stop("play mode ended");
        if (change == PlayModeStateChange.EnteredEditMode && File.Exists(RequestFile))
        {
            File.Delete(RequestFile);
            EditorApplication.delayCall += Start;
        }
    }

    private static void Begin()
    {
        if (routine != null) return;
        SessionState.SetBool(RunKey,false);
        Directory.CreateDirectory(OutDir);
        foreach (var f in Directory.GetFiles(OutDir)) File.Delete(f);
        log = new StreamWriter(Path.Combine(OutDir,"log.txt")) { AutoFlush = true };
        shot = 0;
        routine = Play();
        resumeAt = 0;
        EditorApplication.update += Step;
    }

    private static void Stop(string why)
    {
        if (routine == null) return;
        Log("END: " + why);
        routine = null; stack.Clear();
        EditorApplication.update -= Step;
        if (actor != null && Application.isPlaying) actor.SetMirrored(false);
        if (keys != null && keys.added) InputSystem.RemoveDevice(keys);
        keys = null;
        log?.Dispose(); log = null;
    }

    // Nested routines (yield return Use(...)) run to their end before the outer one goes on.
    private static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
    private static void Step()
    {
        if (routine == null || !EditorApplication.isPlaying) { Stop("not playing"); return; }
        if (Time.realtimeSinceStartup < resumeAt) return;
        try
        {
            if (stack.Count == 0) stack.Push(routine);
            while (stack.Count > 0)
            {
                var top = stack.Peek();
                if (!top.MoveNext()) { stack.Pop(); continue; }
                if (top.Current is IEnumerator inner) { stack.Push(inner); continue; }
                if (top.Current is float wait) resumeAt = Time.realtimeSinceStartup + wait;
                return;
            }
            Stop("done");
        }
        catch (System.Exception e) { Log("EXCEPTION " + e); Stop("exception"); }
    }

    private static void Log(string line)
    {
        line = $"[{Time.realtimeSinceStartup:0.0}] {line}";
        Debug.Log("[TowerAutoPlay] " + line);
        log?.WriteLine(line);
    }
    private static void Shot(string name)
    {
        string file = Path.Combine(OutDir,$"{++shot:00}_{name}.png");
        ScreenCapture.CaptureScreenshot(file);
        Log("screenshot " + file);
    }
    private static TempleTowerState S => view.State;

    // ---------------- the run ----------------
    private static IEnumerator Play()
    {
        for (float t = 0; t < 60 && (stage = Object.FindFirstObjectByType<TempleTowerStage>()) == null; t += .5f) yield return .5f;
        if (stage == null) { Log("FAIL: no TempleTowerStage"); yield break; }
        var phaseField = typeof(ForestStageBase).GetField("phase",BindingFlags.Instance | BindingFlags.NonPublic);
        for (float t = 0; t < 60 && phaseField.GetValue(stage).ToString() != "Playing"; t += .25f) yield return .25f;
        Log("phase " + phaseField.GetValue(stage));
        view = Object.FindFirstObjectByType<TempleTowerView>();
        actor = (ClimbActorController)typeof(ForestStageBase).GetField("actor",BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stage);
        cam = Object.FindFirstObjectByType<ClimbCameraController>();
        keys = InputSystem.AddDevice<Keyboard>("TowerAutoPlayKeyboard");
        var s = S;
        Log($"seed {s.seed} facing {string.Join(",",s.facing)} jars {string.Join(",",s.wanted)} eagle {s.Eagle} mirrors {string.Join(",",s.mirrors)} " +
            $"answer {string.Join(",",s.mirrorAnswer)} code {string.Join(",",s.code)}");
        pos = view.transform.InverseTransformPoint(actor.transform.position); pos.y = 0;
        yaw = actor.transform.eulerAngles.y;
        actor.SetMirrored(true);
        yield return 1.5f;
        Shot("start");

        // 1 vine gate: torch → two braziers.
        yield return Use(Dev(TempleDevice.Torch,0));
        yield return Use(Dev(TempleDevice.Brazier,0));
        yield return Use(Dev(TempleDevice.Brazier,1));
        yield return 2.5f;
        Shot("vines_burnt");
        Log("fire " + S.fire);

        // 2 into the hub, up the tower, read the three roofs and the mosaic.
        yield return Go(new Vector3(0,0,9),new Vector3(0,0,13),new Vector3(-6,0,17));
        yield return Tower();

        // 3 guardian chamber (west).
        yield return Go(new Vector3(-8,0,19),new Vector3(-8,0,24),new Vector3(-12,0,24),new Vector3(-15,0,24));
        for (int i = 0; i < 4; i++)
        {
            var d = Dev(TempleDevice.Statue,i);
            while (!TempleTowerState.Has(S.solved,0) && S.statues[i] != S.facing[i]) yield return Use(d);
        }
        Log("guardians solved " + TempleTowerState.Has(S.solved,0));
        Shot("guardians_solved");
        yield return Use(Dev(TempleDevice.Tablet,0));
        yield return Go(new Vector3(-15,0,24),new Vector3(-12,0,24),new Vector3(-8,0,24),new Vector3(-8,0,16),new Vector3(8,0,16),new Vector3(8,0,24),
            new Vector3(12,0,24),new Vector3(13,0,24));

        // 4 water chamber (east): each elephant's handle, then onto the stone it raised.
        yield return Face(new Vector3(24,0,24));
        Shot("water_before");
        for (int k = 0; k < 3; k++)
        {
            var handle = Dev(TempleDevice.Lever,k);
            if (k > 0) yield return Go(new Vector3(TempleTowerView.StoneX[k - 1],0,TempleTowerView.StoneZ));
            Log($"elephant {k}: jars {S.wanted[k]}");
            if (k == 0) yield return Use(handle);
            else yield return UseHere(handle);
            // The aim keys, as a player would hold them.
            float deadline = Time.realtimeSinceStartup + 40;
            while (!S.LaneDone(k) && Time.realtimeSinceStartup < deadline)
            {
                Vector2 steer = S.SteerTo(S.NextJar());
                var held = new List<Key>();
                if (steer.x > .3f) held.Add(Key.D); else if (steer.x < -.3f) held.Add(Key.A);
                if (steer.y > .3f) held.Add(Key.W); else if (steer.y < -.3f) held.Add(Key.S);
                InputSystem.QueueStateEvent(keys,new KeyboardState(held.ToArray()));
                yield return null;
            }
            InputSystem.QueueStateEvent(keys,new KeyboardState());
            if (!S.LaneDone(k)) throw new System.InvalidOperationException("Could not fill the jars of lane "+k);
            Shot("aim" + (k + 1));
            yield return 4.2f;
            Shot("elephant" + (k + 1));
            Log($"stone {k} top {view.StoneTop(k):0.00}");
        }
        yield return Go(new Vector3(TempleTowerView.StoneX[2],0,TempleTowerView.StoneZ),new Vector3(29.5f,0,24));
        yield return 1f;
        Log("water solved " + TempleTowerState.Has(S.solved,1));
        Shot("water_solved");
        yield return Use(Dev(TempleDevice.Tablet,1));
        yield return Face(new Vector3(14,0,24));
        Shot("stones_back");
        yield return Go(new Vector3(TempleTowerView.StoneX[2],0,24),new Vector3(TempleTowerView.StoneX[1],0,24),new Vector3(TempleTowerView.StoneX[0],0,24));
        yield return Go(new Vector3(13,0,24),new Vector3(12,0,24),new Vector3(8,0,24),new Vector3(8,0,30.5f),new Vector3(-6,0,30.5f),
            new Vector3(-9.5f,0,33.5f),new Vector3(-9.5f,0,36),new Vector3(-8,0,38));

        // 5 light chamber: first a look at where the light lands now, then the mirrors.
        yield return Face(new Vector3(-4,0,44));
        Shot("light_before");
        for (int i = 0; i < 6 && !TempleTowerState.Has(S.solved,2); i++)
        {
            var d = Dev(TempleDevice.Mirror,i);
            while (!TempleTowerState.Has(S.solved,2) && S.mirrors[i] != S.mirrorAnswer[i]) { yield return Use(d); Shot("mirror" + (i + 1)); }
        }
        Log("light solved " + TempleTowerState.Has(S.solved,2) + " exit " + S.Trace(null));
        yield return 1.5f;
        yield return Face(new Vector3(-4,0,44));
        Shot("light_solved");
        yield return Use(Dev(TempleDevice.Tablet,2));
        yield return Go(new Vector3(-9.5f,0,38),new Vector3(-9.5f,0,35),new Vector3(-6,0,33));

        // 6 tablets into the hub altar sockets.
        yield return Use(Dev(TempleDevice.Socket,2));
        yield return Go(new Vector3(-8.5f,0,31));
        yield return Use(Dev(TempleDevice.Socket,0));
        yield return Go(new Vector3(-8.5f,0,16),new Vector3(8.5f,0,16));
        yield return Use(Dev(TempleDevice.Socket,1));
        Shot("sockets");

        // Set the three chamber numbers at the seal.
        for (int guard = 0; guard < 40 && S.exitOpen == 0; guard++)
        {
            int i = 0;
            while (i < 3 && S.dials[i] == S.code[i]) i++;
            if (i == 3) { Log("dials match but no open?"); break; }
            yield return Use(Dev(TempleDevice.Dial,i));
        }
        Log("exit open " + S.exitOpen);
        yield return 2.5f;
        Shot("seal_open");

        // 9 escape.
        yield return Go(Run,new Vector3(8,0,33),new Vector3(8,0,37),new Vector3(8,0,145.6f));
        yield return 2f;
        Log("escaped " + S.escaped + " phase " + phaseField.GetValue(stage));
        Shot("end");
        // Stage_Vault: chest -> carry-home shot (about 11 s) -> region result.
        for (int k = 0; k < 4 && phaseField.GetValue(stage).ToString() != "Finished"; k++)
        {
            yield return 3.5f;
            Log("phase " + phaseField.GetValue(stage));
            Shot("return" + k);
        }
        yield return 3f;
        Log("phase " + phaseField.GetValue(stage));
        Shot("result");
    }


    private static IEnumerator Tower()
    {
        float top = TempleTowerView.TowerTop;
        yield return Go(new Vector3(-3,0,18.6f),TempleTowerView.RopeLeave);
        yield return Face(TempleTowerView.RopeFoot);
        yield return Rope(true,TempleTowerView.RopeFoot,TempleTowerView.RopeFoot + Vector3.up * (top - .7f),
            new Vector3(0,top + .45f,TempleTowerView.RopeTop.z),TempleTowerView.RopeArrive);
        Shot("rope_top");
        // West roof (guardians), east roof (water), north (light chamber), then the monkey mosaic.
        yield return Read(0,-90); yield return Read(1,90); yield return Read(2,0);
        yield return Go(new Vector3(0,top,22.6f));
        yield return Face(TempleTowerView.RopeTop + Vector3.back);
        yield return Rope(false,TempleTowerView.RopeTop + Vector3.up * .4f,TempleTowerView.RopeFoot + Vector3.up * (top - .7f),
            TempleTowerView.RopeFoot,TempleTowerView.RopeLeave);
        yield return Go(new Vector3(-3,0,18.6f),new Vector3(-6,0,17));
    }

    // The stage's own rope start (E), then the same path drawn here while the character follows.
    private static IEnumerator Rope(bool up, params Vector3[] path)
    {
        yield return .4f;
        typeof(TempleTowerStage).GetMethod("StartRope",BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage,new object[]{up});
        Log("rope " + (up ? "up" : "down") + " · hint '" + Message() + "'");
        foreach (var p in path)
            yield return Go(Mathf.Abs(p.y - pos.y) > 2 ? (up ? 6.5f : 10f) : 3.5f,p);
    }

    private static IEnumerator Read(int post, float lookYaw)
    {
        yield return Use(Dev(TempleDevice.Readable,post));
        float oldPitch = cam.Pitch, oldDistance = cam.Distance;
        yaw = lookYaw; MirrorHere(Vector3.zero);
        // Low over the parapet, looking out and down at the roof (about 20° below the horizon).
        float pitch = post == 3 ? 60 : 24;
        for (float t = 0; t < 1.2f; t += Time.deltaTime) { cam.Yaw = Mathf.LerpAngle(cam.Yaw,lookYaw,.08f); cam.Pitch = Mathf.Lerp(cam.Pitch,pitch,.08f); yield return null; }
        cam.Yaw = lookYaw; cam.Pitch = pitch; cam.Distance = post == 3 ? 5 : 3.5f;
        yield return .8f;
        Shot("tower_post" + post);
        yield return 2.5f;
        cam.Pitch = oldPitch; cam.Distance = oldDistance;
    }

    private static TempleTowerDevice Dev(TempleDevice kind, int index)
    {
        foreach (var d in view.Devices) if (d.station.kind == kind && d.station.index == index) return d;
        return null;
    }

    // Walk next to the device, face it, press E.
    private static IEnumerator Use(TempleTowerDevice d)
    {
        Vector3 at = view.transform.InverseTransformPoint(d.transform.position);
        Vector3 stand = StandPoint(d,at);
        yield return Go(stand);
        yield return Face(at);
        yield return .45f;
        var picked = view.Select(actor.transform);
        if (picked != d) Log($"WARN selection is {(picked != null ? picked.name : "none")}, wanted {d.name}");
        int rev = S.revision;
        InputSystem.QueueStateEvent(keys,new KeyboardState(Key.E));
        yield return null;
        InputSystem.QueueStateEvent(keys,new KeyboardState());
        for (float t = 0; t < .4f && S.revision == rev; t += Time.deltaTime) yield return null;
        if (S.revision == rev)
        {
            Log($"WARN E had no effect on {d.station.kind} {d.station.index}: calling the stage directly");
            typeof(TempleTowerStage).GetMethod("Use",BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage,new object[]{d});
        }
        Log($"{d.station.kind} {d.station.index} → rev {S.revision} value {S.lastValue} · '{Message()}'");
        yield return .9f;
    }

    private static string Message()
    {
        var f = typeof(ForestStageBase).GetField("message",BindingFlags.Instance | BindingFlags.NonPublic)
             ?? typeof(ForestStageBase).GetField("shown",BindingFlags.Instance | BindingFlags.NonPublic);
        return f != null ? f.GetValue(stage) as string : "";
    }

    // A spot 1.3 m from the device, inside its room, where the stage's own selection picks it.
    // Presses E on a device next to where the runner already stands (no walking).
    private static IEnumerator UseHere(TempleTowerDevice d)
    {
        yield return Face(view.transform.InverseTransformPoint(d.transform.position));
        yield return .3f;
        yield return PressHere(d);
    }

    private static IEnumerator PressHere(TempleTowerDevice d)
    {
        int rev = S.revision;
        InputSystem.QueueStateEvent(keys,new KeyboardState(Key.E));
        yield return null;
        InputSystem.QueueStateEvent(keys,new KeyboardState());
        for (float t = 0; t < .4f && S.revision == rev; t += Time.deltaTime) yield return null;
        if (S.revision == rev)
            typeof(TempleTowerStage).GetMethod("Use",BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage,new object[]{d});
        Log($"{d.station.kind} {d.station.index} → rev {S.revision} value {S.lastValue} · '{Message()}'");
        yield return .9f;
    }

    private static Vector3 StandPoint(TempleTowerDevice d, Vector3 at)
    {
        Vector3 best = at + Vector3.back * 1.3f; float bestCost = float.PositiveInfinity;
        var room = view.layout.rooms[d.station.room];
        bool onTop = at.y > 5;
        for (int k = 0; k < 8; k++)
        {
            Vector3 dir = Quaternion.Euler(0,k * 45,0) * Vector3.forward, p = at + dir * 1.3f;
            if (onTop) { if (Mathf.Abs(p.x) > 2.6f || Mathf.Abs(p.z - 24) > 2.6f) continue; }
            else if (d.station.room == 2 && d.station.kind != TempleDevice.Tablet && p.x > TempleTowerView.PoolWest - .5f) continue;   // the ledge, not the pool
            else if (Mathf.Abs(p.x - room.center.x) > room.size.x * .5f - .7f || Mathf.Abs(p.z - room.center.y) > room.size.y * .5f - .7f) continue;
            bool clear = true; TempleTowerDevice pick = null; float score = float.PositiveInfinity;
            foreach (var o in view.Devices)
            {
                Vector3 op = view.transform.InverseTransformPoint(o.transform.position);
                Vector3 delta = op - p;
                if (o != d && Mathf.Abs(delta.y) < 2 && new Vector2(delta.x,delta.z).magnitude < .9f) clear = false;
                if (!o.CanInteract(S) || Mathf.Abs(delta.y) > 2.2f) continue;
                delta.y = 0;
                if (delta.magnitude > o.Range) continue;
                float cost = delta.magnitude - .8f * Vector3.Dot(-dir,delta.normalized);
                if (cost < score) { score = cost; pick = o; }
            }
            if (!clear || pick != d) continue;
            float c = Vector3.Distance(p,pos);
            if (c < bestCost) { bestCost = c; best = p; }
        }
        return best;
    }

    private static IEnumerator Go(params Vector3[] points) => Go(Walk,points);
    private static IEnumerator Go(float speed, params Vector3[] points)
    {
        foreach (var target in points)
        {
            while (true)
            {
                Vector3 to = target - pos;
                float step = speed * Time.deltaTime;
                Vector3 flat = new Vector3(to.x,0,to.z);
                if (flat.sqrMagnitude > .0001f) yaw = Mathf.MoveTowardsAngle(yaw,Mathf.Atan2(flat.x,flat.z) * Mathf.Rad2Deg,540 * Time.deltaTime);
                if (to.magnitude <= step) { pos = target; MirrorHere(Vector3.zero); break; }
                Vector3 v = to.normalized * speed;
                pos += to.normalized * step;
                MirrorHere(v);
                cam.Yaw = Mathf.LerpAngle(cam.Yaw,yaw,2.2f * Time.deltaTime);
                yield return null;
            }
        }
    }

    private static IEnumerator Face(Vector3 local)
    {
        Vector3 d = local - pos; d.y = 0;
        float want = Mathf.Atan2(d.x,d.z) * Mathf.Rad2Deg;
        for (float t = 0; t < .5f; t += Time.deltaTime)
        {
            yaw = Mathf.MoveTowardsAngle(yaw,want,540 * Time.deltaTime);
            cam.Yaw = Mathf.LerpAngle(cam.Yaw,want,4 * Time.deltaTime);
            MirrorHere(Vector3.zero);
            yield return null;
        }
        yaw = want; MirrorHere(Vector3.zero);
    }

    private static void MirrorHere(Vector3 localVelocity)
    {
        var t = view.transform;
        actor.MirrorTo(t.TransformPoint(pos + Vector3.up * .05f),yaw + t.eulerAngles.y,t.TransformDirection(localVelocity),true);
    }
}
