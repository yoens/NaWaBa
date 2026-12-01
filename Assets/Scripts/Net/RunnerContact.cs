using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Hazard contact while a game player is the runner (decided 2026-12-01): the runner's PC detects
// that its character touched a hazard (trap, ghost, snowball) and reports it; the host confirms
// the hit with its own rules. Hazards call Report first:
//  - on the runner's PC it sends the contact and returns true (the stage rules are off there);
//  - on the host, a character that follows the runner's PC (Mirrored) ignores hazards, because
//    the reported contact comes instead (HostIgnores).
// Objects are named by their place in the scene (SceneIndex): the same scene file on every PC.
public static class RunnerContact
{
    // Set by RunnerControl while this PC is the runner; (kind, index).
    public static Action<string, int> Reporter { get; set; }

    // True = handled here, do not judge locally: every game player's PC (a watcher never judges;
    // the runner's PC sends the contact).
    public static bool Report<T>(string kind, T component) where T : Component
    {
        if (!GameSession.IsGamePlayer) return false;
        if (Reporter != null)
        {
            int index = SceneIndex.Of(component);
            if (index >= 0) Reporter(kind, index);
        }
        return true;
    }

    public static bool HostIgnores(ClimbActorController actor) => actor != null && actor.Mirrored;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Reporter = null;
}

// A stable number for every component of a type in the active scene: ordered by hierarchy path
// (and sibling order), identical on every PC that loads the same scene. Rebuilt per scene load.
public static class SceneIndex
{
    private static readonly Dictionary<Type, List<Component>> lists = new Dictionary<Type, List<Component>>();
    private static int builtFor = -1;

    public static int Of<T>(T component) where T : Component
    {
        if (component == null) return -1;
        return List(typeof(T)).IndexOf(component);
    }

    public static T Get<T>(int index) where T : Component
    {
        List<Component> list = List(typeof(T));
        return index >= 0 && index < list.Count ? list[index] as T : null;
    }

    public static IReadOnlyList<Component> All<T>() where T : Component => List(typeof(T));

    // Objects made at run time (e.g. snowballs) are not in it; call after a scene finished loading.
    private static List<Component> List(Type type)
    {
        Scene scene = SceneManager.GetActiveScene();
        if (builtFor != scene.handle)
        {
            lists.Clear();
            builtFor = scene.handle;
        }
        if (lists.TryGetValue(type, out List<Component> list)) return list;
        list = new List<Component>();
        foreach (UnityEngine.Object found in UnityEngine.Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (found is Component c && c.gameObject.scene == scene) list.Add(c);
        list.Sort((a, b) => string.CompareOrdinal(Path(a.transform), Path(b.transform)));
        lists[type] = list;
        return list;
    }

    // "Root/Child#2/Leaf#0": names plus sibling numbers, so two objects with one name differ.
    private static string Path(Transform t)
    {
        var parts = new List<string>();
        for (Transform p = t; p != null; p = p.parent) parts.Add(p.name + "#" + p.GetSiblingIndex().ToString("D4"));
        parts.Reverse();
        return string.Join("/", parts);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        lists.Clear();
        builtFor = -1;
    }
}
