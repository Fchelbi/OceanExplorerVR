using UnityEngine;
var sb = new System.Text.StringBuilder();
foreach (var a in Object.FindObjectsByType<AlligatorSwim>())
{
    var rig = a.transform.Find("AlligatorRig");
    int legs = 0, spine = 0;
    if (rig) foreach (Transform t in rig) { if (t.name.StartsWith("Leg")) legs++; else spine++; }
    sb.AppendLine(a.name + " enabled=" + a.enabled + " spine=" + spine + " legs=" + legs + " pos=" + a.transform.position + " smr=" + a.GetComponentsInChildren<SkinnedMeshRenderer>().Length);
}
return sb.ToString();
