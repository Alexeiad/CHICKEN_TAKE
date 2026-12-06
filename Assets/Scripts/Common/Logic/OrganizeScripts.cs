using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

// Положи в Assets/Editor/OrganizeScripts.cs
// Tools -> Organize Scripts -> 1. Preview (dry run)   - ничего не меняет, пишет план в OrganizePlan.txt (корень проекта)
// Tools -> Organize Scripts -> 2. Apply               - применяет план (файлы двигаются через AssetDatabase, .meta и GUID сохраняются)
//
// Итоговая структура: Assets/Scripts/<Фича>/<Вид>, где вид = Behaviours, Views, Data, Services, Interfaces, Enums, Installers...
// Классы, заканчивающиеся на UI / UIBase, переименовываются в View / ViewBase.
// Файл переименовывается под имя класса, если они не совпадают.
public static class OrganizeScripts
{
    const string Target = "Assets/Scripts";
    static readonly string[] ScanRoots = { "Assets/_Scripts", "Assets/Scripts" };
    static readonly string[] SkipParts = { "/Editor/", "/Plugins/", "/PROMETEO", "/Zenject", "/TextMesh Pro/" };

    // порядок важен: первое совпадение по части имени побеждает
    static readonly (string feature, string[] keys)[] Features =
    {
        ("Audio",        new[] { "Audio", "Music", "Footstep", "FMOD" }),
        ("Camera",       new[] { "Camera" }),
        ("Track",        new[] { "Track", "Road", "Spline", "Waypoint" }),
        ("Vehicles",     new[] { "Vehicle", "UFO" }),
        ("Chicken",      new[] { "Chicken", "Quest" }),
        ("Events",       new[] { "Zone", "Event" }),
        ("Race",         new[] { "Race" }),
        ("Bots",         new[] { "Bot" }),
        ("Player",       new[] { "Player" }),
        ("Interaction",  new[] { "Interact" }),
        ("Debug",        new[] { "Test", "Tester", "Procedural" }),
        ("Save",         new[] { "Save", "Profile", "JsonFile", "Serializer", "SettingsLoader" }),
        ("Settings",     new[] { "Settings" }),
        ("Localization", new[] { "Localiz", "Translation" }),
        ("Tutorial",     new[] { "Tutorial", "InformationPoint" }),
        ("BuildingMenu", new[] { "Building" }),
        ("Entities",     new[] { "Entity", "Entities", "Movement" }),
        ("Bootstrap",    new[] { "Bootstrap", "SceneLoader", "GameState", "Gate", "SceneInstaller" }),
        ("UI",           new[] { "UIBase", "ViewBase", "Pause", "Speedometer", "TMP", "Hover" }),
    };

    static readonly Regex TypeRx = new Regex(
        @"^[ \t]*(?:\[[^\]\n]*\][ \t]*)*(?:(?:public|internal|private|protected|static|abstract|sealed|partial|readonly|unsafe)[ \t]+)*(class|struct|interface|enum)[ \t]+(\w+)(?:[ \t]*<[^>\n]*>)?(?:[ \t]*:[ \t]*([^{\n;]+))?",
        RegexOptions.Multiline);

    class TypeInfo { public string Kind, Name; public List<string> Bases; }
    class Item { public string Path, Type, NewType, Dest, Note; }

    [MenuItem("Tools/Organize Scripts/1. Preview (dry run)")]
    static void Preview() => Run(false);

    [MenuItem("Tools/Organize Scripts/2. Apply")]
    static void Apply()
    {
        if (EditorUtility.DisplayDialog("Organize Scripts",
                "Файлы будут переименованы и перемещены. Ты закоммитил проект и смотрел план (Preview)?",
                "Применить", "Отмена"))
            Run(true);
    }

    static void Run(bool apply)
    {
        var items = Plan();

        var sb = new StringBuilder();
        var moving = items.Where(i => i.Dest != i.Path).ToList();
        sb.AppendLine($"Файлов в плане: {items.Count}, переедет: {moving.Count}, на месте: {items.Count - moving.Count}");
        sb.AppendLine();
        foreach (var it in moving)
        {
            sb.Append(it.Path).Append("\n    -> ").Append(it.Dest);
            if (it.NewType != it.Type) sb.Append($"   [класс {it.Type} -> {it.NewType}]");
            if (it.Note != null) sb.Append($"   [{it.Note}]");
            sb.AppendLine();
        }
        foreach (var it in items.Where(i => i.Dest == i.Path && i.Note != null))
            sb.AppendLine($"{it.Path}   [{it.Note}]");

        File.WriteAllText("OrganizePlan.txt", sb.ToString());
        Debug.Log($"[Organize] План записан в OrganizePlan.txt (корень проекта). Переедет файлов: {moving.Count}");
        if (!apply) return;

        EditorApplication.LockReloadAssemblies();
        try
        {
            // 1. переименования классов в коде (UI -> View)
            var renames = items.Where(i => i.NewType != i.Type).ToList();
            if (renames.Count > 0)
            {
                foreach (var f in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
                {
                    var fp = f.Replace('\\', '/');
                    if (fp.Contains("/Plugins/") || fp.EndsWith("OrganizeScripts.cs") || fp.EndsWith("BulkRename.cs")) continue;
                    var t = File.ReadAllText(f);
                    var o = t;
                    foreach (var r in renames)
                        t = Regex.Replace(t, $@"\b{Regex.Escape(r.Type)}\b", r.NewType);
                    if (t != o) File.WriteAllText(f, t);
                }
            }

            // 2. переименовать файл под класс и переместить
            foreach (var it in moving)
            {
                var cur = it.Path;
                var wantName = Path.GetFileNameWithoutExtension(it.Dest);
                if (Path.GetFileNameWithoutExtension(cur) != wantName)
                {
                    var e = AssetDatabase.RenameAsset(cur, wantName);
                    if (!string.IsNullOrEmpty(e)) { Debug.LogError($"[Organize] Rename {cur}: {e}"); continue; }
                    cur = Path.GetDirectoryName(cur).Replace('\\', '/') + "/" + wantName + ".cs";
                }
                EnsureFolder(Path.GetDirectoryName(it.Dest).Replace('\\', '/'));
                if (cur != it.Dest)
                {
                    var e2 = AssetDatabase.MoveAsset(cur, it.Dest);
                    if (!string.IsNullOrEmpty(e2)) Debug.LogError($"[Organize] Move {cur}: {e2}");
                }
            }

            // 3. убрать опустевшие папки
            foreach (var root in ScanRoots)
                if (Directory.Exists(root)) DeleteEmpty(root, true);
        }
        finally
        {
            EditorApplication.UnlockReloadAssemblies();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }
        Debug.Log("[Organize] Готово");
    }

    static List<Item> Plan()
    {
        var files = new List<(string path, List<TypeInfo> types)>();
        foreach (var root in ScanRoots)
        {
            if (!Directory.Exists(root)) continue;
            foreach (var f in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                var p = f.Replace('\\', '/');
                if (SkipParts.Any(s => p.Contains(s))) continue;
                var types = new List<TypeInfo>();
                foreach (Match m in TypeRx.Matches(File.ReadAllText(f)))
                    types.Add(new TypeInfo
                    {
                        Kind = m.Groups[1].Value,
                        Name = m.Groups[2].Value,
                        Bases = BaseNames(m.Groups[3].Success ? m.Groups[3].Value : "")
                    });
                if (types.Count > 0) files.Add((p, types));
            }
        }

        var bases = new Dictionary<string, List<string>>();
        foreach (var (_, ts) in files)
            foreach (var t in ts)
                if (!bases.ContainsKey(t.Name)) bases[t.Name] = t.Bases;
        var allNames = new HashSet<string>(bases.Keys);

        var items = new List<Item>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, ts) in files.OrderBy(x => x.path))
        {
            var fileName = Path.GetFileNameWithoutExtension(path);
            var main = ts.FirstOrDefault(t => t.Name == fileName)
                    ?? ts.FirstOrDefault(t => t.Kind == "class" &&
                           (Derives(t.Name, "MonoBehaviour", bases) || Derives(t.Name, "ScriptableObject", bases)))
                    ?? ts.FirstOrDefault(t => t.Kind == "class")
                    ?? ts[0];

            var newType = Regex.Replace(main.Name, @"UI(Base)?$", "View$1");
            string note = null;
            if (newType != main.Name && allNames.Contains(newType))
            {
                note = "имя занято, класс не переименован";
                newType = main.Name;
            }

            var dest = $"{Target}/{FeatureOf(main.Name, path)}/{KindOf(main, bases)}/{newType}.cs";
            if (!used.Add(dest))
            {
                note = "конфликт пути, файл остаётся на месте";
                dest = path;
                newType = main.Name;
            }
            else if (dest != path && fileName != newType && ts.Count > 1)
                note = (note == null ? "" : note + "; ") + "в файле несколько типов, файл переименован под главный";

            items.Add(new Item { Path = path, Type = main.Name, NewType = newType, Dest = dest, Note = note });
        }
        return items;
    }

    static string FeatureOf(string name, string path)
    {
        foreach (var (feature, keys) in Features)
            if (keys.Any(k => name.IndexOf(k, StringComparison.Ordinal) >= 0)) return feature;
        // по имени не нашли: пробуем по старому пути (например, .../Chicken/States/EatingState.cs)
        foreach (var (feature, keys) in Features)
            if (keys.Any(k => path.IndexOf(k, StringComparison.Ordinal) >= 0)) return feature;
        return "Common";
    }

    static string KindOf(TypeInfo t, Dictionary<string, List<string>> b)
    {
        switch (t.Kind)
        {
            case "interface": return "Interfaces";
            case "enum": return "Enums";
            case "struct": return "Models";
        }

        string k;
        if (Derives(t.Name, "MonoInstaller", b) || Derives(t.Name, "ScriptableObjectInstaller", b) ||
            Derives(t.Name, "Installer", b) || t.Name.EndsWith("Installer"))
            k = "Installers";
        else if (Derives(t.Name, "ScriptableObject", b))
            k = "Data";
        else if (t.Name.EndsWith("Presenter"))
            k = "Presenters";
        else if (Derives(t.Name, "MonoBehaviour", b))
            k = (t.Name.EndsWith("View") || t.Name.EndsWith("ViewBase") || t.Name.EndsWith("UI") ||
                 t.Name.EndsWith("UIBase") || t.Name.EndsWith("Panel") || t.Name.EndsWith("Dialog")) ? "Views" : "Behaviours";
        else if (t.Name.EndsWith("State"))
            k = "States";
        else if (Regex.IsMatch(t.Name, "(Service|Gateway|Serializer|Registry|Factory|Provider)$") ||
                 Derives(t.Name, "ITickable", b) || Derives(t.Name, "IInitializable", b))
            k = "Services";
        else
            k = "Logic";

        if (t.Name.EndsWith("Base")) k += "/Base";
        return k;
    }

    static List<string> BaseNames(string raw)
    {
        var res = new List<string>();
        if (string.IsNullOrWhiteSpace(raw)) return res;
        var cut = raw.IndexOf(" where ", StringComparison.Ordinal);
        if (cut >= 0) raw = raw.Substring(0, cut);
        foreach (var part in raw.Split(','))
        {
            var p = Regex.Replace(part.Trim(), @"<.*$", "");
            p = p.Substring(p.LastIndexOf('.') + 1).Trim();
            if (p.Length > 0) res.Add(p);
        }
        return res;
    }

    static bool Derives(string name, string target, Dictionary<string, List<string>> bases, HashSet<string> seen = null)
    {
        seen ??= new HashSet<string>();
        if (!seen.Add(name)) return false;
        if (!bases.TryGetValue(name, out var list)) return false;
        foreach (var b in list)
            if (b == target || Derives(b, target, bases, seen)) return true;
        return false;
    }

    static void DeleteEmpty(string dir, bool isRoot)
    {
        foreach (var d in Directory.GetDirectories(dir))
            DeleteEmpty(d.Replace('\\', '/'), false);
        if (isRoot) return;
        if (Directory.GetDirectories(dir).Length == 0 && Directory.GetFiles(dir).All(f => f.EndsWith(".meta")))
            AssetDatabase.DeleteAsset(dir);
    }

    static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        var parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }
}