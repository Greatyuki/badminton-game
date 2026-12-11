// Copied into an isolated project's Assets/Editor for batch verification.
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Shot = DoublesRecoveryLesson.Shot;

[InitializeOnLoad]
public static class RecoverySmoke
{
    private const string Active = "RecoverySmoke.Active";
    static RecoverySmoke()
    {
        EditorApplication.playModeStateChanged += state => {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Active, false))
                new GameObject("Recovery validation").AddComponent<RecoverySmokeDriver>();
        };
    }

    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Main Camera", typeof(Camera)).tag = "MainCamera";
        var court = new GameObject("TacticalCourt");
        var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Court/badminton_court.fbx");
        if (model != null) UnityEngine.Object.Instantiate(model, court.transform);
        court.AddComponent<TacticalCourtSetup>();
        court.AddComponent<TacticalRallyPreview>();
        court.AddComponent<TacticalShotTrainer>();
        EditorSceneManager.SaveScene(court.scene, "Assets/Smoke.unity");
        SessionState.SetBool(Active, true);
        EditorApplication.EnterPlaymode();
    }

    public static void Finish(int code)
    {
        SessionState.SetBool(Active, false);
        EditorApplication.Exit(code);
    }
}

public sealed class RecoverySmokeDriver : MonoBehaviour
{
    private int checks;
    private bool failed;
    private int editorSearchErrors;
    private TacticalShotTrainer trainer;
    private Mouse mouse;
    private float deadline;
    private static readonly BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    private void OnEnable()
    {
        Application.logMessageReceived += Log;
        deadline = Time.realtimeSinceStartup + 80f;
    }

    private void OnDisable() => Application.logMessageReceived -= Log;
    private void Update()
    {
        if (Time.realtimeSinceStartup > deadline) { Debug.LogError("RECOVERY TEST TIMEOUT"); RecoverySmoke.Finish(1); }
    }

    private void Log(string message, string stack, LogType type)
    {
        // Unity 6000.5's search index can fail in this fresh batch-only project.
        // Report that editor-only failure separately; never suppress game/runtime errors.
        if (type == LogType.Exception && stack.Contains("UnityEditor.Search.SearchDatabase") && stack.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup"))
        {
            editorSearchErrors++;
            return;
        }
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) failed = true;
    }

    private void Check(bool valid, string message)
    {
        checks++;
        if (!valid) throw new Exception("RECOVERY CHECK FAILED: " + message);
    }

    private static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Private).SetValue(obj, value);
    private static void Invoke(object obj, string name) => obj.GetType().GetMethod(name, Private).Invoke(obj, null);
    private Transform Marker(string name) => trainer.transform.Find("Tactical Markers/" + name);
    private bool Visible(string name) => trainer.transform.Find("Recovery Training Visuals/" + name).GetComponent<LineRenderer>().enabled;

    private void Click(Vector2 position)
    {
        InputSystem.QueueStateEvent(mouse, new MouseState { position = position });
        InputSystem.Update();
        InputSystem.QueueStateEvent(mouse, new MouseState { position = position }.WithButton(MouseButton.Left));
        InputSystem.Update();
        mouse.MakeCurrent();
        var ray = Camera.main.ScreenPointToRay(position);
        trainer.TryCourtPoint(ray, out var hit);
        Debug.Log("CLICK screen=" + Screen.width + "x" + Screen.height + " point=" + position + " mouse=" + mouse.position.ReadValue() + " pressed=" + mouse.leftButton.wasPressedThisFrame + " pixelRect=" + Camera.main.pixelRect + " local=" + hit + " stage=" + trainer.CurrentStage);
        Invoke(trainer, "ReadCourtClick");
        InputSystem.QueueStateEvent(mouse, new MouseState { position = position });
        InputSystem.Update();
    }

    private IEnumerator Start()
    {
        yield return null;
        trainer = UnityEngine.Object.FindFirstObjectByType<TacticalShotTrainer>();
        Check(trainer != null && trainer.enabled, "trainer starts");
        // The hidden batch editor has no focused Game view; explicitly route test input to Play mode.
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
        mouse = InputSystem.AddDevice<Mouse>("Recovery test mouse");
        Set(trainer, "incomingDuration", 0.1f);
        trainer.ResetRally();

        foreach (Shot shot in Enum.GetValues(typeof(Shot)))
        {
            var p = DoublesRecoveryLesson.Get(shot);
            var center = new Vector3(p.Recovery.center.x, DoublesRecoveryLesson.Floor, p.Recovery.center.y);
            Check(p.FlightTime > 0, shot + " flight duration");
            Check(Vector3.Distance(DoublesRecoveryLesson.Arc(DoublesRecoveryLesson.Contact, p.Landing, p.ArcLift, 0), DoublesRecoveryLesson.Contact) < 0.001f, shot + " contact endpoint");
            Check(Vector3.Distance(DoublesRecoveryLesson.Arc(DoublesRecoveryLesson.Contact, p.Landing, p.ArcLift, 1), p.Landing) < 0.001f, shot + " landing endpoint");
            float netTime = -DoublesRecoveryLesson.Contact.x / (p.Landing.x - DoublesRecoveryLesson.Contact.x);
            Check(DoublesRecoveryLesson.Arc(DoublesRecoveryLesson.Contact, p.Landing, p.ArcLift, netTime).y > 1.55f, shot + " clears net");
            Check(p.Landing.x > 0 && p.Landing.x <= 6.7f && Mathf.Abs(p.Landing.z) <= 3.05f, shot + " landing in far court");
            foreach (Rect rect in new[] { p.Recovery, p.Threat })
                Check(rect.xMin >= -6.7f && rect.xMax < 0 && rect.yMin >= -3.05f && rect.yMax <= 3.05f, shot + " area within own court");
            Check(DoublesRecoveryLesson.Assess(p, center).StartsWith("回位合理"), shot + " recommended center");
            Check(DoublesRecoveryLesson.Assess(p, p.Partner).StartsWith("与搭档过近"), shot + " partner overlap");
            Check(DoublesRecoveryLesson.Assess(p, new Vector3(-6.5f, 0, center.z)).StartsWith("站位偏后"), shot + " too far back");
            Check(DoublesRecoveryLesson.Assess(p, new Vector3(-0.15f, 0, 2.9f)).StartsWith("站位偏前"), shot + " too far forward");

            trainer.ResetRally();
            while (trainer.CurrentStage == TacticalShotTrainer.Stage.Incoming) yield return null;
            Check(trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice, shot + " awaits shot");
            Set(trainer, "elapsed", 1000f);
            yield return null;
            Check(trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice, shot + " no automatic shot");
            trainer.ChooseShot(shot);
            Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Outgoing, shot + " starts outgoing");
            while (trainer.CurrentStage == TacticalShotTrainer.Stage.Outgoing) yield return null;
            Check(trainer.CurrentStage == TacticalShotTrainer.Stage.RecoveryChoice, shot + " awaits recovery");
            Check(Vector3.Distance(Marker("PLAYER").localPosition, DoublesRecoveryLesson.ReceiverStart) < 0.001f, shot + " player not auto-positioned");
            Check(Vector3.Distance(Marker("PARTNER").localPosition, p.Partner) < 0.001f, shot + " partner moved");
            Check(!Visible("Suggested area") && !Visible("Next shot caution"), shot + " answer initially hidden");
            Set(trainer, "elapsed", 1000f);
            yield return null;
            Check(trainer.CurrentStage == TacticalShotTrainer.Stage.RecoveryChoice, shot + " no automatic recovery");

            Check(!trainer.SubmitRecovery(new Vector3(2, 0, 0)), shot + " rejects opponent half");
            Check(!trainer.SubmitRecovery(new Vector3(-2, 0, 4)), shot + " rejects outside court");
            Click(new Vector2(Screen.width - 20, Screen.height / 2));
            Check(trainer.CurrentStage == TacticalShotTrainer.Stage.RecoveryChoice, shot + " UI panel click excluded");
            Click(Camera.main.WorldToScreenPoint(trainer.transform.TransformPoint(new Vector3(2, DoublesRecoveryLesson.Floor, 0))));
            Check(trainer.CurrentStage == TacticalShotTrainer.Stage.RecoveryChoice, shot + " mouse opponent half excluded");
            trainer.ShowHint();
            Check(trainer.HintUsed && Visible("Suggested area"), shot + " hint recorded");
            Set(trainer, "paused", true);
            Check(!trainer.SubmitRecovery(center), shot + " pause blocks submission");
            Set(trainer, "paused", false);
            Click(Camera.main.WorldToScreenPoint(trainer.transform.TransformPoint(center)));
            Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Feedback, shot + " actual mouse input submits");
            Check(trainer.Feedback.StartsWith("回位合理"), shot + " mouse correct feedback");
            Check(Vector3.Distance(trainer.ChosenPosition, center) < 0.03f, shot + " projected click correct");
            Check(Visible("Suggested area") && Visible("Next shot caution"), shot + " shows explanation areas");
            trainer.RetryRecovery();
            Check(trainer.CurrentStage == TacticalShotTrainer.Stage.RecoveryChoice && !trainer.HintUsed && !Visible("Suggested area"), shot + " retry hides answer");
            Check(trainer.SubmitRecovery(new Vector3(-6.5f, 0, center.z)) && trainer.Feedback.StartsWith("站位偏后"), shot + " retry alternate feedback");
            yield return null;
        }

        var host = trainer.transform;
        host.SetPositionAndRotation(new Vector3(3, 2, -4), Quaternion.Euler(5, 42, 3));
        host.localScale = new Vector3(1.2f, 0.8f, 1.5f);
        Vector3 expected = new Vector3(-3, DoublesRecoveryLesson.Floor, 1);
        Vector3 world = host.TransformPoint(expected);
        Check(trainer.TryCourtPoint(new Ray(world + host.up * 10, -host.up), out Vector3 recovered) && Vector3.Distance(expected, recovered) < 0.001f, "ray works with transformed court");
        host.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        host.localScale = Vector3.one;
        trainer.ResetRally();
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Incoming && trainer.Feedback == "" && !trainer.HintUsed, "reset clears state");
        trainer.enabled = false;
        yield return null;
        Check(!host.Find("Recovery Training Visuals").gameObject.activeSelf, "disable hides owned visuals");
        trainer.enabled = true;
        yield return null;
        Check(host.Find("Recovery Training Visuals").gameObject.activeSelf, "reenable restores visuals");
        InputSystem.RemoveDevice(mouse);
        Debug.Log("RECOVERY VALIDATION: " + checks + " checks; runtime errors=" + failed + "; separate editor search errors=" + editorSearchErrors);
        RecoverySmoke.Finish(failed ? 1 : 0);
    }
}
