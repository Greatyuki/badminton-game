using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Shot = DoublesSituationLesson.Shot;

[InitializeOnLoad]
public static class SequenceSmoke
{
    static SequenceSmoke()
    {
        EditorApplication.playModeStateChanged += state => {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("SequenceSmoke", false))
                new GameObject("Sequence validation").AddComponent<SequenceSmokeDriver>();
        };
    }
    public static void Run()
    {
        if (!Application.dataPath.Replace('\\', '/').Contains("/Temp/SequenceValidationProject/")) throw new Exception("Isolated project required");
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        SessionState.SetBool("SequenceSmoke", true);
        var window = EditorWindow.GetWindow(typeof(Editor).Assembly.GetType("UnityEditor.GameView"));
        window.position = new Rect(0, 0, 1280, 746);
        EditorApplication.EnterPlaymode();
    }
}
public sealed class SequenceSmokeDriver : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    TacticalShotTrainer trainer;
    int checks, errors, searchErrors;
    bool completed;
    float deadline;
    void OnEnable() { deadline = Time.realtimeSinceStartup + 180; Application.logMessageReceived += OnLog; }
    void OnDisable() => Application.logMessageReceived -= OnLog;
    void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Exception && stack.Contains("UnityEditor.Search.SearchDatabase") && stack.Contains("IndexationOnStartup")) { searchErrors++; return; }
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
    }
    void Update()
    {
        if (!completed && Time.realtimeSinceStartup > deadline) { Debug.LogError("SEQUENCE TIMEOUT"); EditorApplication.Exit(1); }
    }
    object Call(string name, params object[] args) => typeof(TacticalShotTrainer).GetMethod(name, Private).Invoke(trainer, args);
    T Get<T>(string name) => (T)typeof(TacticalShotTrainer).GetField(name, Private).GetValue(trainer);
    void Set(string name, object value) => typeof(TacticalShotTrainer).GetField(name, Private).SetValue(trainer, value);
    void Check(bool valid, string name) { if (!valid) { completed = true; Debug.LogError("SEQUENCE FAILED: " + name); EditorApplication.Exit(1); throw new Exception(name); } checks++; Debug.Log("SEQUENCE PASS " + name); }
    IEnumerator Start()
    {
        yield return null;
        trainer = FindFirstObjectByType<TacticalShotTrainer>();
        Check(trainer != null && trainer.Situation != null, "real scene initialized");
        SetSize(1280, 720);
        yield return null; yield return null;
        float elapsed = Get<float>("elapsed");
        for (int i=0;i<5;i++) yield return null;
        Check(Get<float>("elapsed") == elapsed, "configuration freezes rally");
        Capture("00-welcome");
        trainer.FinishWelcome();
        yield return new WaitForSecondsRealtime(0.8f);
        yield return null;
        Check(Get<bool>("welcomeDone"), "welcome hands over to lesson selection");
        Capture("01-lesson");
        Set("configurationStep", 1);
        yield return null; yield return null;
        Capture("02-opponent");
        Set("configurationStep", 2);
        trainer.ConfigureLesson(DoublesAnalysisLesson.Lesson.ChangeLine, DoublesAnalysisLesson.OpponentStyle.Smash);
        Set("elapsed", trainer.Situation.IncomingDuration);
        Call("Update");
        yield return null; yield return null;
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice, "incoming pauses at shot question");
        Check(FindFirstObjectByType<TacticalCourtView>() == null, "right panel uses pure 2D map");
        Vector3 expectedEye = trainer.transform.TransformPoint(trainer.PlayerPosition + Vector3.up * DoublesSituationLesson.EyeHeight);
        Check(Vector3.Distance(Camera.main.transform.position, expectedEye) < 0.001f && !Camera.main.orthographic, "left view uses player eye");
        float horizontal = Camera.VerticalToHorizontalFieldOfView(Camera.main.fieldOfView, Camera.main.pixelRect.width / Camera.main.pixelRect.height);
        Check(horizontal >= 105f && horizontal <= 113f, "wide view with vertical field of view cap");
        Capture("03-shot");
        Call("SelectShotOption", 0);
        Check(Get<bool>("awaitingDirection") && trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice && trainer.Response == null,
            "shot selection reveals only direction, without launching");
        yield return null; yield return null;
        Capture("04-direction");
        Call("SelectShotDirection", 1);
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Outgoing && !Get<bool>("awaitingDirection"), "direction launches selected shot");
        Vector3 before = trainer.PlayerPosition;
        trainer.MoveRecovery(Vector2.up, 0.1f);
        Check(Vector3.Distance(before, trainer.PlayerPosition) < 0.001f, "no recovery input during flight");
        Set("elapsed", trainer.Exchange.TimeToOpponent + 0.01f);
        Call("Update");
        yield return null; yield return null;
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.RecoveryChoice && !trainer.EditingPartnerPosition, "own recovery is the next question");
        Capture("05-own-position");
        var chosen = new Vector3(-3.5f, DoublesRecoveryLesson.Floor, -1.1f);
        Set("plannedPosition", chosen); Set("hasPlannedPosition", true);
        Check(!trainer.ConfirmRecovery() && trainer.EditingPartnerPosition && trainer.SelectedReturn == null, "own confirmation advances only to partner");
        Check(Vector3.Distance(chosen, trainer.PlayerPosition) < 0.001f, "own selected map position applied");
        yield return null; yield return null;
        Capture("06-partner-position");
        chosen = new Vector3(-2.1f, DoublesRecoveryLesson.Floor, 1.2f);
        Set("plannedPosition", chosen); Set("hasPlannedPosition", true);
        Check(trainer.ConfirmRecovery() && trainer.CurrentStage == TacticalShotTrainer.Stage.OpponentReturn, "partner confirmation launches opponent reply");
        Check(Vector3.Distance(chosen, trainer.PartnerPosition) < 0.001f, "partner selected map position applied");
        Set("elapsed", trainer.SelectedReturn.Duration + 0.01f); Call("Update");
        yield return null; yield return null;
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Feedback, "reply completes before result choices appear");
        Capture("07-result");
        int shotNumber = trainer.ShotNumber;
        trainer.ContinueExample();
        Check(trainer.ShotNumber == shotNumber + 1 && trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice && !Get<bool>("awaitingDirection"), "next rally starts with a fresh single question");
        SetSize(800,600);
        yield return null; yield return null;
        Capture("08-narrow-shot");
        trainer.ConfigureLesson(DoublesAnalysisLesson.Lesson.ServeNet, DoublesAnalysisLesson.OpponentStyle.Net);
        yield return null; yield return null;
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice && trainer.Situation.Options.Length == 1, "serve has one legal choice");
        Call("SelectShotOption", 0);
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Outgoing && !Get<bool>("awaitingDirection"), "serve skips an irrelevant direction question");
        // Check every lesson, shot and direction still reaches a separate own/partner planning pair.
        for(int lesson=0;lesson<5;lesson++)
        for(int direction=0;direction<3;direction++)
        {
            trainer.ConfigureLesson((DoublesAnalysisLesson.Lesson)lesson, DoublesAnalysisLesson.OpponentStyle.Smash);
            Set("elapsed", trainer.Situation.IncomingDuration); Call("Update");
            var options = trainer.Situation.Options;
            for (int option=0;option<options.Length;option++)
            {
                trainer.ConfigureLesson((DoublesAnalysisLesson.Lesson)lesson, DoublesAnalysisLesson.OpponentStyle.Smash);
                Set("elapsed", trainer.Situation.IncomingDuration); Call("Update");
                Call("SelectShotOption", option);
                if(Get<bool>("awaitingDirection")) Call("SelectShotDirection", direction);
                if(trainer.CurrentStage != TacticalShotTrainer.Stage.Outgoing) continue;
                Set("elapsed", trainer.Exchange.TimeToOpponent + 0.01f); Call("Update");
                Check(!trainer.ConfirmRecovery() && trainer.EditingPartnerPosition, "branch " + lesson + "/" + direction + "/" + option + " owns first step");
                Check(trainer.ConfirmRecovery(), "branch partner step completes");
                Set("elapsed", trainer.SelectedReturn.Duration + 0.01f); Call("Update");
                Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Feedback, "branch result reachable");
            }
        }
        SetSize(800,600);
        trainer.ConfigureLesson(DoublesAnalysisLesson.Lesson.ChangeLine, DoublesAnalysisLesson.OpponentStyle.Smash);
        Set("elapsed", trainer.Situation.IncomingDuration); Call("Update");
        Call("SelectShotOption", 0); Call("SelectShotDirection", 0);
        Set("elapsed", trainer.Exchange.TimeToOpponent + 0.01f); Call("Update");
        yield return null; yield return null;
        Capture("09-narrow-recovery");
        var probe = ScriptableObject.CreateInstance<SequenceMapProbe>();
        probe.trainer = trainer;
        probe.position = new Rect(0,0,400,306);
        probe.Show();
        yield return null; yield return null;
        probe.SendEvent(new Event {type=EventType.MouseDown,button=0,mousePosition=new Vector2(200,96)});
        Check(!Get<bool>("hasPlannedPosition"), "map ignores opponent half");
        probe.SendEvent(new Event {type=EventType.MouseDown,button=0,mousePosition=new Vector2(200,236)});
        Check(Get<bool>("hasPlannedPosition"), "map click selects own court position");
        var mapped=Get<Vector3>("plannedPosition");
        Check(mapped.x < -0.35f && mapped.x >= -6.55f && Mathf.Abs(mapped.z) < 0.05f, "map pointer uses court metre coordinates");
        probe.Close();
        trainer.TogglePause();
        Debug.Log("SEQUENCE VALIDATION checks=" + checks + " runtimeErrors=" + errors + " editorSearchErrors=" + searchErrors);
        completed = true;
        SessionState.SetBool("SequenceSmoke",false);
        EditorApplication.Exit(errors == 0 ? 0 : 1);
    }
    static void SetSize(int width, int height)
    {
        var assembly=typeof(Editor).Assembly;
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var sizesType=assembly.GetType("UnityEditor.GameViewSizes");
        var sizes=typeof(ScriptableSingleton<>).MakeGenericType(sizesType).GetProperty("instance",BindingFlags.Static|BindingFlags.Public).GetValue(null);
        var group=sizesType.GetMethod("GetGroup",flags).Invoke(sizes,new[]{Enum.Parse(assembly.GetType("UnityEditor.GameViewSizeGroupType"),"Standalone")});
        var size=Activator.CreateInstance(assembly.GetType("UnityEditor.GameViewSize"),flags,null,new object[]{Enum.Parse(assembly.GetType("UnityEditor.GameViewSizeType"),"FixedResolution"),width,height,"Sequence check"},null);
        group.GetType().GetMethod("AddCustomSize",flags).Invoke(group,new[]{size});
        int count=(int)group.GetType().GetMethod("GetTotalCount",flags).Invoke(group,null);
        var window=EditorWindow.GetWindow(assembly.GetType("UnityEditor.GameView"));
        window.GetType().GetProperty("selectedSizeIndex",flags).SetValue(window,count-1);
        window.Repaint();
    }
    static void Capture(string name)
    {
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var window=EditorWindow.GetWindow(typeof(Editor).Assembly.GetType("UnityEditor.GameView"));
        window.GetType().GetProperty("renderIMGUI",flags).SetValue(window,true);
        var rendered=(RenderTexture)window.GetType().GetMethod("RenderView",flags).Invoke(window,new object[]{new Vector2(Screen.width,Screen.height),false});
        var previous=RenderTexture.active; RenderTexture.active=rendered;
        var image=new Texture2D(rendered.width,rendered.height,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,rendered.width,rendered.height),0,0);
        var pixels=image.GetPixels();
        for(int y=0;y<image.height/2;y++) for(int x=0;x<image.width;x++)
        { int a=y*image.width+x,b=(image.height-1-y)*image.width+x; var pixel=pixels[a]; pixels[a]=pixels[b];pixels[b]=pixel; }
        image.SetPixels(pixels);image.Apply();
        File.WriteAllBytes("D:/badminton game/Logs/SequenceValidation/"+name+".png",image.EncodeToPNG());
        Destroy(image);RenderTexture.active=previous;
        Debug.Log("SEQUENCE CAPTURE "+name+" "+rendered.width+"x"+rendered.height);
    }
}


public sealed class SequenceMapProbe : EditorWindow
{
    public TacticalShotTrainer trainer;
    void OnGUI()
    {
        typeof(TacticalShotTrainer).GetMethod("DrawMiniMap",BindingFlags.Instance|BindingFlags.NonPublic)
            .Invoke(trainer,new object[]{new Rect(0,0,400,280)});
    }
}
