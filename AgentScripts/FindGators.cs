var sb = new System.Text.StringBuilder();
foreach (var t in UnityEngine.Object.FindObjectsByType<UnityEngine.Transform>(UnityEngine.FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None))
{
    var n = t.name.ToLower();
    if (!(n.Contains("alli") || n.Contains("croc") || n.Contains("gator"))) continue;
    if (t.parent != null && t.parent.name.ToLower().Contains("alli")) continue;
    var path = t.name; var p = t.parent; while (p != null) { path = p.name + "/" + path; p = p.parent; }
    sb.AppendLine(path + " pos=" + t.position + " rot=" + t.eulerAngles + " scale=" + t.lossyScale + " active=" + t.gameObject.activeInHierarchy);
    foreach (var c in t.GetComponents<UnityEngine.Component>()) sb.AppendLine("   comp " + c.GetType().Name);
    foreach (var r in t.GetComponentsInChildren<UnityEngine.Renderer>(true)) { var mf = r.GetComponent<UnityEngine.MeshFilter>(); sb.AppendLine("   R " + r.name + " " + r.GetType().Name + " b=" + r.bounds.size + " mesh=" + (mf? mf.sharedMesh.name + " v=" + mf.sharedMesh.vertexCount + " readable=" + mf.sharedMesh.isReadable : "-")); }
    var src = UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject);
    sb.AppendLine("   src " + (src ? UnityEditor.AssetDatabase.GetAssetPath(src) : "none"));
}
return sb.ToString();
