using UnityEngine;
string outp = "";
foreach (var name in new[]{"alligator","alligator (1)"})
{
    var root = GameObject.Find(name).transform;
    var smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>();
    var layers = new int[smrs.Length];
    Vector3 c = Vector3.zero; int n = 0;
    var rig = root.Find("AlligatorRig");
    foreach (Transform t in rig) if (t.name.StartsWith("Spine")) { c += t.position; n++; }
    c /= n;
    float len = Vector3.Distance(rig.Find("Spine0").position, rig.Find("Spine21").position);
    for (int i = 0; i < smrs.Length; i++) { layers[i] = smrs[i].gameObject.layer; smrs[i].gameObject.layer = 31; }
    foreach (var view in new[]{"top","side"})
    {
        var go = new GameObject("TmpShotCam"); var cam = go.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = len * 0.7f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.25f,0.35f,0.45f);
        cam.cullingMask = 1 << 31;
        cam.nearClipPlane = 1f; cam.farClipPlane = len * 10f;
        if (view == "top") { go.transform.position = c + Vector3.up * len * 4f; go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); }
        else { var fwd = (rig.Find("Spine0").position - c); fwd.y = 0; var side = Vector3.Cross(Vector3.up, fwd.normalized); go.transform.position = c + side * len * 4f; go.transform.rotation = Quaternion.LookRotation(-side, Vector3.up); }
        var lgo = new GameObject("TmpLight"); var light = lgo.AddComponent<Light>(); light.type = LightType.Directional; light.cullingMask = 1 << 31; light.intensity = 2f; lgo.transform.rotation = go.transform.rotation * Quaternion.Euler(20, 20, 0);
        var rt = new RenderTexture(640, 640, 24); cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt; var tex = new Texture2D(640, 640, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0,0,640,640),0,0); tex.Apply(); RenderTexture.active = null;
        var path = "AgentScripts/play_" + view + "_" + name.Replace(" ","").Replace("(","").Replace(")","") + "_" + Time.frameCount + ".png";
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        outp += path + "\n";
        cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(go); Object.DestroyImmediate(lgo); Object.DestroyImmediate(tex);
    }
    for (int i = 0; i < smrs.Length; i++) smrs[i].gameObject.layer = layers[i];
}
return outp;
