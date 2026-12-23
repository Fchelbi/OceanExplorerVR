using UnityEngine;
var outp = "";
int seed = 101;
foreach (var name in new[]{"alligator","alligator (1)","alligator (2)","alligator (3)"})
{
    var go = GameObject.Find(name);
    var c = go.GetComponent<AlligatorSwim>();
    if (c == null) c = UnityEditor.Undo.AddComponent<AlligatorSwim>(go);
    c.seed = seed; seed += 97;
    UnityEditor.EditorUtility.SetDirty(c);
    outp += name + " ok\n";
}
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
return outp;
