using UnityEngine;
string outp = "";
foreach (var name in new[]{"alligator","alligator (1)"})
{
    var root = GameObject.Find(name).transform;
    var b = new Bounds(); bool first = true;
    foreach (var r in root.GetComponentsInChildren<Renderer>()) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
    var go = new GameObject("TmpShotCam"); var cam = go.AddComponent<Camera>();
    cam.orthographic = true; cam.orthographicSize = Mathf.Max(b.size.x, b.size.z) * 0.55f;
    cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.gray;
    cam.nearClipPlane = 1f; cam.farClipPlane = b.size.y * 4f + 100f;
    // mark root local axes: draw from above, root local X shown? we log directions
    go.transform.position = b.center + Vector3.up * (b.size.y * 2f + 10f);
    go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
    var light = new GameObject("TmpLight").AddComponent<Light>(); light.type = LightType.Directional; light.transform.rotation = Quaternion.Euler(70, 30, 0); light.intensity = 1.5f;
    var rt = new RenderTexture(768, 768, 24); cam.targetTexture = rt; cam.Render();
    RenderTexture.active = rt; var tex = new Texture2D(768, 768, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0,0,768,768),0,0); tex.Apply(); RenderTexture.active = null;
    var path = "AgentScripts/top_" + name.Replace(" ","").Replace("(","").Replace(")","") + ".png";
    System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
    outp += path + " worldX of rootLocalX=" + root.TransformDirection(Vector3.right).ToString("F2") + " rootLocalY->" + root.TransformDirection(Vector3.up).ToString("F2") + " center=" + b.center + "\n";
    cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(go); Object.DestroyImmediate(light.gameObject); Object.DestroyImmediate(tex);
}
return outp;
