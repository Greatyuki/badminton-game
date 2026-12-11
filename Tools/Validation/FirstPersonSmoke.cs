// Copy this file into an isolated project's Assets/Editor; never run in the user's active project.
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using Shot = DoublesSituationLesson.Shot;

[InitializeOnLoad]
public static class FirstPersonSmoke
{
    private const string Active = "FirstPersonSmoke.Active";
    static FirstPersonSmoke()
    {
        EditorApplication.playModeStateChanged += state => {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Active, false))
                new GameObject("First person validation").AddComponent<FirstPersonSmokeDriver>();
        };
    }

    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Main Camera", typeof(Camera)).tag = "MainCamera";
        var light = new GameObject("Validation light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.2f;
        light.transform.rotation = Quaternion.Euler(45, -25, 0);
        RenderSettings.ambientLight = Color.gray;
        var court = new GameObject("TacticalCourt");
        var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Court/badminton_court.fbx");
        if (model != null) UnityEngine.Object.Instantiate(model, court.transform);
        court.AddComponent<TacticalCourtSetup>();
        court.AddComponent<TacticalRallyPreview>();
        court.AddComponent<TacticalShotTrainer>();
        EditorSceneManager.SaveScene(court.scene, "Assets/FirstPersonSmoke.unity");
        SessionState.SetBool(Active, true);
        EditorApplication.EnterPlaymode();
    }

    public static void Finish(int code)
    {
        SessionState.SetBool(Active, false);
        EditorApplication.Exit(code);
    }
}

public sealed class FirstPersonSmokeDriver : MonoBehaviour
{
    private int checks, editorSearchErrors;
    private bool failed;
    private float deadline;
    private TacticalShotTrainer trainer;
    private Keyboard keyboard;
    private Mouse mouse;
    private static readonly BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private const float Epsilon = 0.001f;

    private void OnEnable()
    {
        Application.logMessageReceived += Log;
        deadline = Time.realtimeSinceStartup + 100f;
    }
    private void OnDisable() => Application.logMessageReceived -= Log;
    private void Update()
    {
        if (Time.realtimeSinceStartup > deadline)
        {
            Debug.LogError("FIRST PERSON VALIDATION TIMEOUT");
            FirstPersonSmoke.Finish(1);
        }
    }
    private void Log(string message, string stack, LogType type)
    {
        // Precisely separate the known fresh-project Unity 6000.5 editor index failure.
        if (type == LogType.Exception && stack.Contains("UnityEditor.Search.SearchDatabase") &&
            stack.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup"))
        {
            editorSearchErrors++;
            return;
        }
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) failed = true;
    }
    private void Check(bool valid, string message)
    {
        checks++;
        if (!valid) throw new Exception("FIRST PERSON CHECK FAILED: " + message);
    }
    private static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Private).SetValue(obj, value);
    private static T Get<T>(object obj, string name) => (T)obj.GetType().GetField(name, Private).GetValue(obj);
    private static void Invoke(object obj, string name) => obj.GetType().GetMethod(name, Private).Invoke(obj, null);
    private Transform Marker(string name) => trainer.transform.Find("Tactical Markers/" + name);
    private LineRenderer Line(string name) => trainer.transform.Find("Recovery Training Visuals/" + name).GetComponent<LineRenderer>();
    private static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < Epsilon;
    private static bool Finite(float value) => !float.IsInfinity(value) && !float.IsNaN(value);

    private void Keys(params Key[] keys)
    {
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        InputSystem.Update();
        keyboard.MakeCurrent();
    }
    private void Press(Key key)
    {
        Keys();
        Keys(key);
        Invoke(trainer, "Update");
        Keys();
    }
    private void Advance()
    {
        Set(trainer, "elapsed", 1000f);
        Invoke(trainer, "Update");
        Invoke(trainer, "LateUpdate");
    }
    private void WalkTo(Vector3 target)
    {
        for (int i = 0; i < 80 && !Near(trainer.PlayerPosition, target); i++)
        {
            Vector3 delta = target - trainer.PlayerPosition;
            var direction = new Vector2(-delta.z, delta.x);
            trainer.MoveRecovery(direction.normalized, Mathf.Min(0.25f, direction.magnitude / 3f));
        }
    }
    private void CheckEye(string context)
    {
        Vector3 expected = trainer.transform.TransformPoint(trainer.PlayerPosition + Vector3.up * DoublesSituationLesson.EyeHeight);
        Check(Near(Camera.main.transform.position, expected), context + " camera stays at player eye");
        Check(!Camera.main.orthographic && Mathf.Abs(Camera.main.fieldOfView - 78f) < Epsilon, context + " perspective camera");
    }

    private void VerifyGeometry()
    {
        Check(DoublesSituationLesson.Count == 3, "three distinct learning situations");
        float[] durations = new float[3], contactSpeeds = new float[3];
        for (int index = 0; index < DoublesSituationLesson.Count; index++)
        {
            var situation = DoublesSituationLesson.GetSituation(index);
            durations[index] = situation.IncomingDuration;
            contactSpeeds[index] = DoublesSituationLesson.IncomingSpeed(situation, 1f);
            Check(situation.Options.Length == 3 && situation.IncomingDuration > 0f, index + " three choices and positive incoming duration");
            Check(Near(DoublesSituationLesson.IncomingPosition(situation, 0), situation.IncomingStart), index + " incoming start");
            Check(Near(DoublesSituationLesson.IncomingPosition(situation, 1), situation.Contact), index + " contact endpoint");
            Check(situation.IncomingStart.x > 0 && situation.Contact.x < 0, index + " incoming crosses into our half");
            Check(Finite(contactSpeeds[index]) && contactSpeeds[index] > 0, index + " finite positive contact speed");
            float earlyX = Mathf.Abs(DoublesSituationLesson.IncomingPosition(situation, .15f).x - DoublesSituationLesson.IncomingPosition(situation, .1f).x);
            float lateX = Mathf.Abs(DoublesSituationLesson.IncomingPosition(situation, .9f).x - DoublesSituationLesson.IncomingPosition(situation, .85f).x);
            Check(earlyX > lateX, index + " horizontal flight decelerates");
            Vector3 previous = situation.IncomingStart;
            bool crossed = false;
            for (int sample = 1; sample <= 400; sample++)
            {
                Vector3 current = DoublesSituationLesson.IncomingPosition(situation, sample / 400f);
                if (previous.x > 0 && current.x <= 0)
                {
                    float netHeight = Mathf.Lerp(previous.y, current.y, previous.x / (previous.x - current.x));
                    Check(netHeight > 1.55f, index + " incoming clears net: " + netHeight);
                    crossed = true;
                    break;
                }
                previous = current;
            }
            Check(crossed, index + " sampled net crossing found");
            foreach (Shot shot in situation.Options)
            {
                var response = DoublesSituationLesson.Evaluate(situation, shot);
                string branch = index + "/" + shot;
                Check(response.Feasible && response.FlightTime > 0f, branch + " offered shot executable");
                Check(!string.IsNullOrEmpty(response.ShotReason) && !string.IsNullOrEmpty(response.RecoveryReason) &&
                    !string.IsNullOrEmpty(response.PartnerTask) && !string.IsNullOrEmpty(response.ThreatNote), branch + " complete explanation");
                float netT = -situation.Contact.x / (response.Landing.x - situation.Contact.x);
                float netHeight = DoublesRecoveryLesson.Arc(situation.Contact, response.Landing, response.ArcLift, netT).y;
                Check(netHeight > 1.55f, branch + " outgoing clears net: " + netHeight);
                Check(response.Landing.x > 0 && response.Landing.x <= 6.7f && Mathf.Abs(response.Landing.z) <= 3.05f, branch + " far-court landing");
                foreach (Rect region in new[] { response.Recovery, response.Threat })
                    Check(region.width > 0 && region.height > 0 && region.xMin >= -6.7f && region.xMax < 0 &&
                        region.yMin >= -3.05f && region.yMax <= 3.05f, branch + " own-half bounded region");
                Vector3 center = new Vector3(response.Recovery.center.x, DoublesRecoveryLesson.Floor, response.Recovery.center.y);
                Check(DoublesSituationLesson.IsRecommended(response, center), branch + " recovery center recommended");
                Check(DoublesSituationLesson.AssessRecovery(response, center).StartsWith("本例回位合理"), branch + " useful center feedback");
                Check(DoublesSituationLesson.AssessRecovery(response, response.Partner).StartsWith("与搭档过近"), branch + " partner overlap feedback");
                Check(!DoublesSituationLesson.IsRecommended(response, new Vector3(2, 0, 0)), branch + " opponent half never recommended");
            }
        }
        Check(durations[0] > durations[1] && durations[1] > durations[2], "slow lift, fast deep ball, fastest attack have distinct durations");
        Check(Mathf.Abs(contactSpeeds[0] - contactSpeeds[1]) > .25f && Mathf.Abs(contactSpeeds[1] - contactSpeeds[2]) > .25f &&
            Mathf.Abs(contactSpeeds[0] - contactSpeeds[2]) > .25f, "contact speed distinguishes incoming situations");
        var readySmash = DoublesSituationLesson.Evaluate(DoublesSituationLesson.GetSituation(0), Shot.Smash);
        var lateSmash = DoublesSituationLesson.Evaluate(DoublesSituationLesson.GetSituation(1), Shot.Smash);
        Check(readySmash.Verdict != lateSmash.Verdict && readySmash.ShotReason != lateSmash.ShotReason, "same shot judged according to incoming situation");
        Check(readySmash.FlightTime < lateSmash.FlightTime && !Near(readySmash.Partner, lateSmash.Partner), "shot quality changes outgoing speed and partner recovery");
        Check(!DoublesSituationLesson.Evaluate(DoublesSituationLesson.GetSituation(2), Shot.Smash).Feasible, "low contact cannot produce overhead smash");
    }

    private IEnumerator Start()
    {
        // Explicit wrapper reports assertion exceptions promptly instead of waiting for the watchdog.
        IEnumerator test = RunTests();
        while (true)
        {
            bool more = false;
            object next = null;
            try { more = test.MoveNext(); if (more) next = test.Current; }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                FirstPersonSmoke.Finish(1);
            }
            if (!more) yield break;
            yield return next;
        }
    }

    private IEnumerator RunTests()
    {
        yield return null;
        trainer = UnityEngine.Object.FindFirstObjectByType<TacticalShotTrainer>();
        Check(trainer != null && trainer.enabled, "trainer starts");
        // Hidden batch editors do not have a focused Game view. Test-only input settings.
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
        keyboard = InputSystem.AddDevice<Keyboard>("First person validation keyboard");
        mouse = InputSystem.AddDevice<Mouse>("First person validation mouse");
        VerifyGeometry();
        CheckEye("initial");
        foreach (Renderer renderer in Marker("PLAYER").GetComponentsInChildren<Renderer>(true))
            Check(!renderer.enabled, "own body marker hidden at eye position");

        trainer.LoadSituation(0);
        Set(trainer, "elapsed", trainer.Situation.IncomingDuration * .35f);
        Invoke(trainer, "Update");
        Invoke(trainer, "LateUpdate");
        var tail = Line("Incoming");
        Vector3 shuttle = trainer.transform.Find("Recovery Training Visuals/Shuttle").localPosition;
        Check(tail.enabled && Near(tail.GetPosition(tail.positionCount - 1), shuttle), "incoming tail ends at present shuttle");
        bool pastOnly = true;
        for (int point = 0; point < tail.positionCount; point++) pastOnly &= tail.GetPosition(point).x >= shuttle.x - Epsilon;
        Check(pastOnly, "incoming trail never discloses future route");

        // The auto-look keeps a useful court reference while still keeping the ball on screen,
        // including the high contact moment where an unconstrained look would show the ceiling.
        for (int incomingIndex = 0; incomingIndex < DoublesSituationLesson.Count; incomingIndex++)
        {
            for (int sampleIndex = 0; sampleIndex <= 40; sampleIndex++)
            {
                float fraction = sampleIndex / 40f;
                trainer.LoadSituation(incomingIndex);
                Set(trainer, "elapsed", trainer.Situation.IncomingDuration * fraction);
                Invoke(trainer, "Update");
                Invoke(trainer, "LateUpdate");
                string sample = incomingIndex + "/" + fraction.ToString("0.00");
                Vector3 ballViewport = Camera.main.WorldToViewportPoint(trainer.transform.Find("Recovery Training Visuals/Shuttle").position);
                Check(ballViewport.z > 0f && ballViewport.x > .02f && ballViewport.x < .98f && ballViewport.y > .02f && ballViewport.y < .98f,
                    "incoming ball stays visible at " + sample + "; projected=" + ballViewport);
                Vector3 localForward = trainer.transform.InverseTransformDirection(Camera.main.transform.forward);
                float autoPitch = -Mathf.Asin(Mathf.Clamp(localForward.y, -1f, 1f)) * Mathf.Rad2Deg;
                Check(autoPitch >= -35.01f && autoPitch <= 40.01f, "auto-look pitch remains court-readable at " + sample);
                CheckEye("incoming " + sample);
            }
            if (incomingIndex == 0) CaptureCamera("first-person-incoming.png");
            if (incomingIndex == 1) CaptureCamera("first-person-deep-contact.png");
        }

        for (int index = 0; index < DoublesSituationLesson.Count; index++)
        {
            var situation = DoublesSituationLesson.GetSituation(index);
            foreach (Shot shot in situation.Options)
            {
                string branch = index + "/" + shot;
                trainer.LoadSituation(index);
                Vector3 start = trainer.PlayerPosition;
                trainer.MoveRecovery(Vector2.up, .25f);
                Check(Near(trainer.PlayerPosition, start) && !trainer.ConfirmRecovery(), branch + " cannot recover before shot");
                trainer.TogglePause();
                float frozen = Get<float>(trainer, "elapsed");
                Invoke(trainer, "Update");
                Check(trainer.IsPaused && Get<float>(trainer, "elapsed") == frozen, branch + " pause freezes flight");
                trainer.TogglePause();
                Advance();
                Check(trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice, branch + " pauses at shot decision");
                Advance();
                Check(trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice, branch + " no automatic shot");
                trainer.ChooseShot(shot);
                Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Outgoing && trainer.CanRecover, branch + " outgoing allows immediate recovery");
                Check(!string.IsNullOrEmpty(trainer.ShotFeedback), branch + " contextual shot feedback");
                Check(!Line("Suggested area").enabled && !Line("Next shot caution").enabled, branch + " answers hidden before submission");
                trainer.MoveRecovery(Vector2.up, .1f);
                Check(Mathf.Abs(trainer.PlayerPosition.x - start.x - .3f) < Epsilon && Mathf.Abs(trainer.PlayerPosition.z - start.z) < Epsilon, branch + " W advances toward net during flight");
                trainer.MoveRecovery(Vector2.right, .1f);
                Check(Mathf.Abs(trainer.PlayerPosition.z - start.z + .3f) < Epsilon, branch + " D moves toward player's right");
                Check(!trainer.ConfirmRecovery(), branch + " cannot confirm before outgoing finishes");
                Invoke(trainer, "LateUpdate");
                CheckEye(branch + " moving");
                Advance();
                Check(trainer.CurrentStage == TacticalShotTrainer.Stage.RecoveryChoice, branch + " waits for recovery confirmation");
                Check(Near(Marker("PARTNER").localPosition, trainer.Response.Partner), branch + " partner assumes branch-specific role");
                Vector3 afterMovement = trainer.PlayerPosition;
                Advance();
                Check(trainer.CurrentStage == TacticalShotTrainer.Stage.RecoveryChoice && Near(trainer.PlayerPosition, afterMovement), branch + " never auto-moves or auto-confirms");
                trainer.TogglePause();
                trainer.MoveRecovery(Vector2.up, .25f);
                trainer.ShowHint();
                Check(Near(trainer.PlayerPosition, afterMovement) && !trainer.ConfirmRecovery() && !trainer.HintUsed, branch + " pause blocks recovery interaction");
                trainer.TogglePause();
                trainer.ShowHint();
                Check(trainer.HintUsed && Line("Suggested area").enabled && Line("Next shot caution").enabled, branch + " requested hint recorded and shown");
                Vector3 center = new Vector3(trainer.Response.Recovery.center.x, DoublesRecoveryLesson.Floor, trainer.Response.Recovery.center.y);
                WalkTo(center);
                Check(Near(trainer.PlayerPosition, center), branch + " recovery can reach reference region");
                Check(trainer.ConfirmRecovery() && trainer.CurrentStage == TacticalShotTrainer.Stage.Feedback, branch + " explicit confirm completes exercise");
                Check(Near(trainer.ChosenPosition, center) && trainer.Feedback.StartsWith("本例回位合理"), branch + " movement location evaluated");
                Check(Line("Your recovery").enabled && Line("Suggested area").enabled, branch + " feedback reveals movement and reference");
                trainer.RetryRecovery();
                Check(trainer.CurrentStage == TacticalShotTrainer.Stage.RecoveryChoice && Near(trainer.PlayerPosition, start) && !trainer.HintUsed && !Line("Suggested area").enabled, branch + " retry restarts own movement with hidden answer");
                Check(trainer.Response.Shot == shot, branch + " retry retains selected response");
                WalkTo(new Vector3(-6.5f, DoublesRecoveryLesson.Floor, -2.8f));
                Check(trainer.ConfirmRecovery() && !trainer.Feedback.StartsWith("本例回位合理"), branch + " different position gives corrective feedback");
                yield return null;
            }
        }

        trainer.LoadSituation(2);
        Advance();
        trainer.ChooseShot(Shot.Smash);
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice && !trainer.Response.Feasible && !string.IsNullOrEmpty(trainer.ShotFeedback), "impossible shot keeps decision active with explanation");

        // The late deep ball is behind the player: starting a manual look must not snap netward.
        trainer.LoadSituation(1);
        Advance();
        Vector3 beforeLook = Camera.main.transform.forward;
        Vector2 lookPosition = Camera.main.pixelRect.center;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = lookPosition });
        InputSystem.Update();
        mouse.MakeCurrent();
        InputSystem.QueueStateEvent(mouse, new MouseState { position = lookPosition }.WithButton(MouseButton.Right));
        InputSystem.Update();
        Invoke(trainer, "ReadLook");
        Invoke(trainer, "LateUpdate");
        Check(Vector3.Dot(beforeLook, Camera.main.transform.forward) > .999f, "zero-delta RMB preserves existing backward-looking direction");
        InputSystem.QueueStateEvent(mouse, new MouseState { position = lookPosition, delta = new Vector2(35, -12) }.WithButton(MouseButton.Right));
        InputSystem.Update();
        Invoke(trainer, "ReadLook");
        Invoke(trainer, "LateUpdate");
        Check(Vector3.Dot(beforeLook, Camera.main.transform.forward) < .999f, "RMB drag changes look direction");
        InputSystem.QueueStateEvent(mouse, new MouseState { position = lookPosition });
        InputSystem.Update();
        Press(Key.F);
        Invoke(trainer, "LateUpdate");
        Check(Vector3.Dot(beforeLook, Camera.main.transform.forward) > .999f, "F restores ball lock after manual look");

        trainer.LoadSituation(0);
        Advance();
        Press(Key.Digit3);
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Outgoing && trainer.Response.Shot == Shot.Smash, "real digit input selects scene option");
        Vector3 beforeKey = trainer.PlayerPosition;
        Press(Key.W);
        Check(trainer.PlayerPosition.x > beforeKey.x, "real W key advances");
        beforeKey = trainer.PlayerPosition;
        Press(Key.D);
        Check(trainer.PlayerPosition.z < beforeKey.z, "real D key moves right");
        Advance();
        beforeKey = trainer.PlayerPosition;
        trainer.MoveRecovery(Vector2.up, 100f);
        Check(Mathf.Abs(trainer.PlayerPosition.x - beforeKey.x - .75f) < Epsilon, "movement time step capped against large jumps");
        for (int i = 0; i < 25; i++) trainer.MoveRecovery(new Vector2(1, 1), .25f);
        Check(Mathf.Abs(trainer.PlayerPosition.x + .35f) < Epsilon && Mathf.Abs(trainer.PlayerPosition.z + 2.9f) < Epsilon, "front and right boundaries enforced");
        for (int i = 0; i < 30; i++) trainer.MoveRecovery(new Vector2(-1, -1), .25f);
        Check(Mathf.Abs(trainer.PlayerPosition.x + 6.55f) < Epsilon && Mathf.Abs(trainer.PlayerPosition.z - 2.9f) < Epsilon, "rear and left boundaries enforced");
        beforeKey = trainer.PlayerPosition;
        trainer.MoveRecovery(Vector2.up, -1);
        Check(Near(beforeKey, trainer.PlayerPosition), "negative movement duration ignored");
        Press(Key.Enter);
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Feedback, "real Enter confirms recovery");
        Invoke(trainer, "LateUpdate");
        CaptureCamera("first-person-feedback.png");
        Press(Key.N);
        Check(trainer.Situation.Index == 1 && trainer.CurrentStage == TacticalShotTrainer.Stage.Incoming, "N advances to different incoming situation");
        trainer.NextSituation();
        trainer.NextSituation();
        Check(trainer.Situation.Index == 0, "next situation wraps");
        Press(Key.Space);
        Check(trainer.IsPaused, "Space pauses");
        Press(Key.R);
        Check(!trainer.IsPaused && trainer.CurrentStage == TacticalShotTrainer.Stage.Incoming && trainer.Situation.Index == 0 && trainer.Response == null && trainer.Feedback == "" && trainer.ShotFeedback == "" && !trainer.HintUsed, "R resets same situation and clears transient state");

        var host = trainer.transform;
        host.SetPositionAndRotation(new Vector3(3, 2, -4), Quaternion.Euler(5, 42, 3));
        host.localScale = new Vector3(1.2f, .8f, 1.5f);
        Invoke(trainer, "LateUpdate");
        CheckEye("transformed court");
        host.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        host.localScale = Vector3.one;
        trainer.ResetLook();
        Invoke(trainer, "LateUpdate");
        Vector3 toShuttle = (host.Find("Recovery Training Visuals/Shuttle").position - Camera.main.transform.position).normalized;
        Check(Vector3.Dot(Camera.main.transform.forward, toShuttle) > .999f, "reset look follows incoming ball without moving eye");
        Vector3 originalPosition = Get<Vector3>(trainer, "originalCameraPosition");
        Quaternion originalRotation = Get<Quaternion>(trainer, "originalCameraRotation");
        Rect originalRect = Get<Rect>(trainer, "originalCameraRect");
        float originalFov = Get<float>(trainer, "originalFieldOfView");
        bool originalOrthographic = Get<bool>(trainer, "originalOrthographic");
        trainer.enabled = false;
        Check(Near(Camera.main.transform.position, originalPosition) && Quaternion.Angle(Camera.main.transform.rotation, originalRotation) < .01f, "disable restores previous camera transform");
        Check(Camera.main.rect == originalRect && Camera.main.orthographic == originalOrthographic && Mathf.Abs(Camera.main.fieldOfView - originalFov) < Epsilon, "disable restores camera projection and viewport");
        Check(!host.Find("Recovery Training Visuals").gameObject.activeSelf, "disable hides training visuals");
        trainer.enabled = true;
        Invoke(trainer, "LateUpdate");
        CheckEye("reenabled");
        Check(host.Find("Recovery Training Visuals").gameObject.activeSelf, "reenable restores visuals");
        InputSystem.RemoveDevice(keyboard);
        InputSystem.RemoveDevice(mouse);
        yield return null;
        Debug.Log("FIRST PERSON VALIDATION: " + checks + " checks; runtime errors=" + failed + "; separate editor search errors=" + editorSearchErrors);
        FirstPersonSmoke.Finish(failed ? 1 : 0);
    }

    private void CaptureCamera(string filename)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
        {
            Debug.Log("FIRST PERSON SNAPSHOT skipped: no graphics device");
            return;
        }
        Camera camera = Camera.main;
        RenderTexture oldTarget = camera.targetTexture, oldActive = RenderTexture.active;
        Rect oldRect = camera.rect;
        var texture = new RenderTexture(1280, 720, 24);
        var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = texture;
            camera.rect = new Rect(0, 0, 1, 1);
            camera.Render();
            RenderTexture.active = texture;
            pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            pixels.Apply();
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Logs/FirstPersonValidation"));
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, filename), pixels.EncodeToPNG());
            Debug.Log("FIRST PERSON SNAPSHOT: " + Path.Combine(folder, filename) + " (camera only; no IMGUI)");
        }
        catch (Exception exception) { Debug.LogWarning("FIRST PERSON SNAPSHOT unavailable: " + exception.Message); }
        finally
        {
            camera.targetTexture = oldTarget;
            camera.rect = oldRect;
            RenderTexture.active = oldActive;
            Destroy(texture);
            Destroy(pixels);
        }
    }
}
