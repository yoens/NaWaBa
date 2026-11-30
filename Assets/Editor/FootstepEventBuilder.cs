using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Menu "NaWaBa/발소리를 애니메이션에 맞추기": puts a footstep event (OnFootstep) on the frames where
// each foot touches the ground in the characters' run animation. All characters share one
// animator controller whose run clip comes from character-female-a.fbx, so one import covers
// them all. The frames are found by playing the clip on the model and following each leg's
// lowest point: a contact = the leg comes down to its lowest height. Other events on the clip
// are kept; running the menu again replaces only the OnFootstep events.
// The events reach ClimbCharacterAnimator.OnFootstep on the character visual.
public static class FootstepEventBuilder
{
    private const string ModelPath = "Assets/Kenney/Character/Models/FBX format/character-female-a.fbx";
    private static readonly string[] Clips = { "sprint", "walk" };
    public const string EventName = "OnFootstep";

    [MenuItem("NaWaBa/발소리를 애니메이션에 맞추기")]
    private static void Run()
    {
        var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (importer == null || model == null)
        {
            EditorUtility.DisplayDialog("NaWaBa 발소리", "캐릭터 모델을 찾지 못했습니다:\n" + ModelPath, "확인");
            return;
        }
        AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__")).ToArray();

        ModelImporterClipAnimation[] settings = importer.clipAnimations;
        if (settings == null || settings.Length == 0) settings = importer.defaultClipAnimations;

        var report = new List<string>();
        GameObject probe = Object.Instantiate(model);
        probe.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            List<Transform> legs = FindLegs(probe.transform);
            if (legs.Count < 2)
            {
                EditorUtility.DisplayDialog("NaWaBa 발소리",
                    "모델에서 왼발·오른발(leg/foot) 부분을 찾지 못했습니다. 발소리는 지금처럼 걷는 속도로 계속 납니다.", "확인");
                return;
            }
            foreach (string name in Clips)
            {
                AnimationClip clip = clips.FirstOrDefault(c => c.name == name);
                int index = System.Array.FindIndex(settings, s => s.name == name || s.takeName == name);
                if (clip == null || index < 0) continue;
                List<(float time, int foot)> contacts = Contacts(probe, clip, legs);
                // Start the sound a little before the foot lands (output delay), see NaWaBaSounds.footstepLead.
                float lead = Lead() / Mathf.Max(0.01f, clip.length);
                for (int c = 0; c < contacts.Count; c++)
                    contacts[c] = (Mathf.Repeat(contacts[c].time - lead, 1f), contacts[c].foot);
                var events = new List<AnimationEvent>(settings[index].events.Where(e => e.functionName != EventName));
                foreach ((float time, int foot) in contacts)
                    events.Add(new AnimationEvent { functionName = EventName, time = time, intParameter = foot });
                settings[index].events = events.OrderBy(e => e.time).ToArray();
                report.Add($"{name}: " + (contacts.Count == 0 ? "발 닿는 순간을 못 찾음"
                    : string.Join(", ", contacts.Select(c => $"{(c.foot == 0 ? "왼발" : "오른발")} {c.time * clip.length:0.00}s"))));
            }
        }
        finally
        {
            Object.DestroyImmediate(probe);
        }

        importer.clipAnimations = settings;
        importer.SaveAndReimport();
        string text = report.Count > 0 ? string.Join("\n", report) : "sprint/walk 클립을 찾지 못했습니다.";
        Debug.Log("[발소리] 애니메이션 이벤트\n" + text);
        EditorUtility.DisplayDialog("NaWaBa 발소리", text, "확인");
    }

    private static float Lead()
    {
        NaWaBaSoundBank bank = Resources.Load<NaWaBaSoundBank>("NaWaBaSounds");
        return bank != null ? bank.footstepLead : 0.06f;
    }

    // Left leg first, then right (by name; else the two lowest parts left / right of the centre).
    private static List<Transform> FindLegs(Transform root)
    {
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        Transform Pick(string side) =>
            all.FirstOrDefault(t => Has(t, "foot") && Has(t, side)) ??
            all.FirstOrDefault(t => Has(t, "leg") && Has(t, side));
        Transform left = Pick("left") ?? Pick("_l") ?? Pick(".l");
        Transform right = Pick("right") ?? Pick("_r") ?? Pick(".r");
        var legs = new List<Transform>();
        if (left != null && right != null && left != right) { legs.Add(left); legs.Add(right); }
        return legs;
    }

    private static bool Has(Transform t, string part) => t.name.ToLowerInvariant().Contains(part);

    // The lowest point of a leg: its mesh corners if it has one, else its deepest child.
    private static float Lowest(Transform leg)
    {
        float low = float.MaxValue;
        foreach (MeshFilter mf in leg.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Bounds b = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(i % 2 == 0 ? b.min.x : b.max.x, (i / 2) % 2 == 0 ? b.min.y : b.max.y, i / 4 == 0 ? b.min.z : b.max.z);
                low = Mathf.Min(low, mf.transform.TransformPoint(corner).y);
            }
        }
        if (low < float.MaxValue) return low;
        foreach (Transform t in leg.GetComponentsInChildren<Transform>(true)) low = Mathf.Min(low, t.position.y);
        return low;
    }

    // Normalized times (0..1) where each foot comes down to the ground.
    private static List<(float, int)> Contacts(GameObject probe, AnimationClip clip, List<Transform> legs)
    {
        const int samples = 240;
        var result = new List<(float, int)>();
        var heights = new float[legs.Count, samples];
        for (int i = 0; i < samples; i++)
        {
            clip.SampleAnimation(probe, clip.length * i / samples);
            for (int f = 0; f < legs.Count; f++) heights[f, i] = Lowest(legs[f]);
        }
        for (int f = 0; f < legs.Count; f++)
        {
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < samples; i++) { min = Mathf.Min(min, heights[f, i]); max = Mathf.Max(max, heights[f, i]); }
            if (max - min < 0.005f) continue;                 // this leg does not lift: no contacts
            float band = min + (max - min) * 0.2f;            // "on the ground"
            // A contact = entering the ground band after being above it (the clip loops).
            for (int i = 0; i < samples; i++)
            {
                float before = heights[f, (i - 1 + samples) % samples];
                if (before > band && heights[f, i] <= band) result.Add(((float)i / samples, f));
            }
        }
        result.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        return result;
    }
}
