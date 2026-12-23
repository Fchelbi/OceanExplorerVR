foreach (var a in UnityEngine.Object.FindObjectsByType<AlligatorSwim>()) { a.maxLegFold = 120f; UnityEditor.EditorUtility.SetDirty(a); }
UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
return "ok";
