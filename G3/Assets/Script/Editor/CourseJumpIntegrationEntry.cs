using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;

internal static class CourseJumpIntegrationEntry
{
    public static void Run()
    {
        var scene = Environment.GetCommandLineArgs().First(arg => arg.EndsWith(".unity"));
        EditorSceneManager.OpenScene(scene);
        EditorApplication.EnterPlaymode();
    }
}
