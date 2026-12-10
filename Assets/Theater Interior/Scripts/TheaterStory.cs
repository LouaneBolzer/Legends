using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public sealed class TheaterStory : MonoBehaviour
{
    const float NightFogDensity = .028f;
    const float PeakFogDensity = .15f;
    const float ClearedFogDensity = .008f;
    const float FogFadeSeconds = 7f;
    const float FogHoldSeconds = .65f;
    static readonly float[] DisappearanceCues = { .21f, .43f, .65f };

    AudioSource music;
    GameObject performanceFog;
    Material performanceFogMaterial;
    VideoPlayer dancer;
    Renderer danceScreen;
    MaterialPropertyBlock originalProjection;
    MaterialPropertyBlock projectionEffect;
    Vector3 stageCenter;
    float projectionOpacity;
    float projectionHalo;
    float projectionWave;
    float repeatDip;
    bool projectionIsAltered;
    int stageSpot;
    double danceTime;
    int completedPasses;
    double secondDanceStarted;
    bool playbackFailed;
    bool ending;
    Transform crown;
    Material gold;
    TheaterPresence presence;
    Camera viewer;
    bool daylight;
    public static bool OverlayActive {get; private set;}
    public static bool ReplayMenuActive {get; private set;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOverlay() { OverlayActive=false; ReplayMenuActive=false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        SceneManager.sceneLoaded -= Enter;
        SceneManager.sceneLoaded += Enter;
    }

    static void Enter(Scene scene, LoadSceneMode mode)
    {
        var anchor = GameObject.Find(scene.name == "TheaterInterior" ? "Stage Dancer Video" : "Theater Door Transition");
        if (anchor && (scene.name == "TheaterInterior" || scene.name == "SampleScene"))
            anchor.AddComponent<TheaterStory>();
    }

    IEnumerator Start()
    {
        dancer = GetComponent<VideoPlayer>();
        if (dancer)
        {
            danceScreen = GetComponent<Renderer>();
            stageCenter = transform.position;
            originalProjection = new MaterialPropertyBlock();
            projectionEffect = new MaterialPropertyBlock();
            danceScreen.GetPropertyBlock(originalProjection);
            danceScreen.GetPropertyBlock(projectionEffect);
            var projection = danceScreen.sharedMaterial;
            projectionOpacity = projection.GetFloat("_GhostOpacity");
            projectionHalo = projection.GetFloat("_HaloOpacity");
            projectionWave = projection.GetFloat("_WaveAmplitude");
            dancer.isLooping=true;
            dancer.loopPointReached+=CompleteDance;
            dancer.errorReceived+=VideoError;
            dancer.Play();
        }
        while (!(viewer=Camera.main)) yield return null;
        presence=new GameObject("Player body and sound").AddComponent<TheaterPresence>();
        presence.Setup(viewer,dancer);
        OverlayActive=false;
        music = gameObject.AddComponent<AudioSource>();
        music.clip = Resources.Load<AudioClip>("TheaterBells");
        music.loop = true;
        music.spatialBlend = 1;
        music.rolloffMode = AudioRolloffMode.Linear;
        music.minDistance = 2;
        music.maxDistance = dancer ? 55 : 28;
        music.volume = dancer ? .85f : .12f;
        music.Play();
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(.105f,.076f,.15f);
        RenderSettings.fogDensity = dancer ? NightFogDensity : .014f;
        if (!dancer)
        {
            OverlayActive=true;
            var title=TheaterVeil.Create(viewer);
            title.Tint(Color.black,1);
            title.Words.text="<size=49>Phi Nang Rum</size>\nThai gost dancer\n\n<size=24>Made by Louane Bolzer and Quentin Moenner</size>";
            yield return new WaitForSeconds(4);
            for(float t=0;t<1;t+=Time.deltaTime/1.5f)
            {
                title.Tint(Color.black,1-t);
                title.Words.color=new Color(1,1,1,1-t);
                yield return null;
            }
            Destroy(title.gameObject);
            OverlayActive=false;
            yield break;
        }

        var entry=TheaterVeil.Create(viewer);
        entry.Tint(Color.black,1);
        float wait=0;
        while((!dancer.isPrepared || dancer.frame<1) && wait<6)
        {wait+=Time.deltaTime;yield return null;}
        for(float t=0;t<1;t+=Time.deltaTime/.65f){entry.Tint(Color.black,1-t);yield return null;}
        Destroy(entry.gameObject);
        yield return BlendDanceRepeat();

        // Start near the end of the second pass. Drive opacity with its own clock
        // because the video clock can jump or wrap between rendered frames.
        // Leave time to cover the last visible frame before the video reaches its end.
        const float videoEndMargin = .25f;
        double fogStart = secondDanceStarted
            + System.Math.Max(dancer.length * .5, dancer.length - FogFadeSeconds - videoEndMargin);
        while (completedPasses == 1 && !playbackFailed && Time.realtimeSinceStartupAsDouble < fogStart)
            yield return null;

        float fogAmount = 0;
        double fogCoveredAt = 0;
        if (!playbackFailed)
        {
            dancer.isLooping = false;
            for (float elapsed = 0; elapsed < FogFadeSeconds && !playbackFailed;)
            {
                fogAmount = Mathf.SmoothStep(0, 1, elapsed / FogFadeSeconds);
                SetPerformanceFog(fogAmount);
                yield return null;
                // Keep a stalled frame from skipping a visible part of the buildup.
                elapsed += Mathf.Min(Time.unscaledDeltaTime, .1f);
            }
            if (!playbackFailed)
            {
                fogAmount = 1;
                SetPerformanceFog(fogAmount);
                fogCoveredAt = Time.realtimeSinceStartupAsDouble;
                // Present a fully covered frame before removing the dancer.
                yield return null;
                RenderSettings.fogDensity = PeakFogDensity;
            }
        }

        // Swap the dancer and chada while the foreground fog is opaque.
        music.Stop();
        danceScreen.enabled = false;
        dancer.Stop();
        var deck=GameObject.Find("Stage deck").GetComponent<Collider>().bounds;
        BuildCrown(new Vector3(transform.position.x,deck.max.y+.012f,transform.position.z));
        crown.GetComponent<XRSimpleInteractable>().enabled=false;

        while (fogAmount == 1 && Time.realtimeSinceStartupAsDouble - fogCoveredAt < FogHoldSeconds)
            yield return null;

        float revealDensity = RenderSettings.fogDensity;
        float revealAmount = fogAmount;
        if (revealAmount > 0)
        {
            double clearStarted = Time.realtimeSinceStartupAsDouble;
            for (float elapsed = 0; elapsed < FogFadeSeconds;
                elapsed = (float)(Time.realtimeSinceStartupAsDouble - clearStarted))
            {
                float clear = Mathf.SmoothStep(0, 1, elapsed / FogFadeSeconds);
                performanceFogMaterial.SetFloat("_Amount", revealAmount * (1 - clear));
                RenderSettings.fogDensity = Mathf.Lerp(revealDensity, ClearedFogDensity, clear);
                yield return null;
            }
        }
        ClearPerformanceFog();
        RenderSettings.fogDensity = ClearedFogDensity;
        yield return new WaitForSeconds(.75f);

        var stageLights = FindObjectsByType<Light>();
        var levels = System.Array.ConvertAll(stageLights, light => light.intensity);
        var sun = new GameObject("Dawn sunlight").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1,.79f,.58f);
        var windows=new System.Collections.Generic.List<Light>();
        foreach(var wall in FindObjectsByType<BoxCollider>())
        {
            if(wall.name!="Side wall" || wall.bounds.center.x<deck.center.x) continue;
            for(int i=-1;i<=1;i++)
            {
                var opening=GameObject.CreatePrimitive(PrimitiveType.Cube);
                opening.name="Clerestory window";
                Destroy(opening.GetComponent<Collider>());
                opening.transform.position=wall.bounds.center+new Vector3(-wall.bounds.extents.x-.06f,1,i*4);
                opening.transform.localScale=new Vector3(.045f,1.8f,.85f);
                var pane=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                pane.color=new Color(.08f,.09f,.12f);
                opening.GetComponent<Renderer>().sharedMaterial=pane;
                var lamp=new GameObject("Window sunlight");
                lamp.transform.SetParent(opening.transform,false);
                var shaft=lamp.AddComponent<Light>();
                shaft.type=LightType.Spot;
                shaft.range=26;
                shaft.spotAngle=37;
                shaft.intensity=0;
                shaft.color=new Color(1,.79f,.50f);
                windows.Add(shaft);
            }
            break;
        }
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Trilight;
        var night = RenderSettings.fogColor;
        for (float elapsedDawn = 0; ; elapsedDawn += Time.deltaTime)
        {
            float t = Mathf.SmoothStep(0,1,elapsedDawn / 14);
            sun.transform.rotation = Quaternion.Euler(4 + 30*t,-55,0);
            sun.intensity = 1.45f*t;
            Color ember=new Color(.94f,.33f,.09f);
            Color goldLight=new Color(1,.84f,.45f);
            Color horizon=Color.Lerp(Color.Lerp(night,ember,Mathf.Clamp01(t*3)),goldLight,Mathf.InverseLerp(.35f,1,t));
            RenderSettings.ambientGroundColor=Color.Lerp(night,horizon,Mathf.Clamp01(t*4));
            RenderSettings.ambientEquatorColor=Color.Lerp(night,horizon,Mathf.InverseLerp(.08f,.75f,t));
            RenderSettings.ambientSkyColor=Color.Lerp(night,goldLight,Mathf.InverseLerp(.24f,1,t));
            sun.color=horizon;
            foreach(var beam in windows)
            {
                beam.transform.rotation=Quaternion.LookRotation(new Vector3(-1,-.85f+.65f*t,.23f));
                beam.color=horizon;
                beam.intensity=8*t;
                beam.transform.parent.GetComponent<Renderer>().sharedMaterial.color=Color.Lerp(night,new Color(1,.86f,.66f),t);
            }
            RenderSettings.fogColor = horizon;
            for (int i=0;i<stageLights.Length;i++)
                if (stageLights[i]) stageLights[i].intensity = levels[i]*(1-t);
            if (t >= 1) break;
            yield return null;
        }
        daylight=true;
        crown.GetComponent<XRSimpleInteractable>().enabled=true;
    }

    IEnumerator BlendDanceRepeat()
    {
        const float fadeOutSeconds = .9f;
        const float fadeInSeconds = .85f;
        const float loopCoverSeconds = .12f;

        while (completedPasses == 0 && !playbackFailed)
        {
            if (dancer.length > 0)
            {
                float remaining = (float)(dancer.length - danceTime);
                repeatDip = Mathf.SmoothStep(0, 1, 1 - remaining / fadeOutSeconds);
            }
            yield return null;
        }

        // Keep the projection invisible during the hidden move back across the stage.
        while (!playbackFailed && Time.realtimeSinceStartupAsDouble - secondDanceStarted < loopCoverSeconds)
            yield return null;

        for (float elapsed = 0; elapsed < fadeInSeconds && !playbackFailed; elapsed += Time.unscaledDeltaTime)
        {
            repeatDip = 1 - Mathf.SmoothStep(0, 1, elapsed / fadeInSeconds);
            yield return null;
        }
        repeatDip = 0;
    }

    void UpdateDanceProjection()
    {
        double frameTime = dancer.frameRate > 0 ? dancer.frame / (double)dancer.frameRate : 0;
        // A loop notification can arrive before the first frame of the new pass.
        // Leave the clock at zero until that frame replaces the previous pass's final pose.
        bool waitingForLoopFrame = completedPasses == 1 && danceTime == 0 && frameTime > dancer.length * .5;
        if (!waitingForLoopFrame)
            danceTime = System.Math.Max(danceTime, frameTime >= 0 ? frameTime : dancer.time);

        int nextSpot = 0;
        float dip = repeatDip;
        foreach (float cue in DisappearanceCues)
        {
            float secondsFromCue = (float)(danceTime - dancer.length * cue);
            if (secondsFromCue >= 0)
                nextSpot++;
            float cueDip = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.12f, .60f, Mathf.Abs(secondsFromCue)));
            dip = Mathf.Max(dip, cueDip);
        }

        // Even if playback skips a cue frame, the position changes only on a hidden frame.
        if (nextSpot != stageSpot)
        {
            stageSpot = nextSpot;
            dip = 1;
        }
        transform.position = stageCenter + Vector3.right * (1.5f - stageSpot);

        if (dip > 0)
        {
            projectionEffect.SetFloat("_GhostOpacity", projectionOpacity * (1 - dip));
            projectionEffect.SetFloat("_HaloOpacity", projectionHalo * (1 - dip));
            projectionEffect.SetFloat("_WaveAmplitude", projectionWave + Mathf.Sin(dip * Mathf.PI) * .0035f);
            danceScreen.SetPropertyBlock(projectionEffect);
            projectionIsAltered = true;
        }
        else if (projectionIsAltered)
        {
            danceScreen.SetPropertyBlock(originalProjection.isEmpty ? null : originalProjection);
            projectionIsAltered = false;
        }
    }

    void SetPerformanceFog(float amount)
    {
        if (!performanceFog)
        {
            performanceFogMaterial = new Material(Resources.Load<Shader>("TheaterPerformanceFog"));
            performanceFog = GameObject.CreatePrimitive(PrimitiveType.Cube);
            performanceFog.name = "Performance fog";
            performanceFog.transform.SetParent(viewer.transform, false);
            performanceFog.transform.localScale = Vector3.one * Mathf.Max(2, viewer.nearClipPlane * 4);
            Destroy(performanceFog.GetComponent<Collider>());
            var fogRenderer = performanceFog.GetComponent<MeshRenderer>();
            fogRenderer.sharedMaterial = performanceFogMaterial;
            fogRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fogRenderer.receiveShadows = false;
            performanceFogMaterial.SetColor("_FogColor", RenderSettings.fogColor);
        }
        performanceFogMaterial.SetFloat("_Amount", amount);
    }

    void ClearPerformanceFog()
    {
        if (performanceFog) Destroy(performanceFog);
        if (performanceFogMaterial) Destroy(performanceFogMaterial);
        performanceFog = null;
        performanceFogMaterial = null;
    }

    void CompleteDance(VideoPlayer source)
    {
        if (++completedPasses == 1)
        {
            danceTime = 0;
            repeatDip = 1;
            secondDanceStarted = Time.realtimeSinceStartupAsDouble;
        }
    }
    void VideoError(VideoPlayer source,string message) => playbackFailed = true;

    void BuildCrown(Vector3 location)
    {
        crown = new GameObject("Golden chada").transform;
        crown.position = location;
        gold = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        gold.color = new Color(.95f,.59f,.13f);
        gold.SetFloat("_Metallic",.25f);
        gold.SetFloat("_Smoothness",.23f);
        gold.SetFloat("_SpecularHighlights",0);
        gold.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        for (int i=0;i<11;i++)
        {
            var tier = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            tier.transform.SetParent(crown,false);
            float width = .30f*Mathf.Pow(.80f,i);
            tier.transform.localScale = new Vector3(width,i==10?.10f:.075f,width);
            tier.transform.localPosition = Vector3.up*(.038f+i*.033f);
            tier.GetComponent<Renderer>().sharedMaterial = gold;
            Destroy(tier.GetComponent<Collider>());
        }
        var box = crown.gameObject.AddComponent<BoxCollider>();
        box.isTrigger=true;
        box.center = Vector3.up*.21f;
        box.size = new Vector3(.3f,.42f,.3f);
        var body = crown.gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        var grab = crown.gameObject.AddComponent<XRSimpleInteractable>();
        grab.colliders.Clear();
        grab.colliders.Add(box);
        grab.selectEntered.AddListener(args=>BeginEnding());
    }

    void Update()
    {
        if (danceScreen && danceScreen.enabled && viewer)
        {
            if (!playbackFailed && dancer.isPrepared && dancer.length > 0)
                UpdateDanceProjection();

            Vector3 away=Vector3.ProjectOnPlane(transform.position-viewer.transform.position,Vector3.up);
            if(away.sqrMagnitude>.001f) transform.rotation=Quaternion.LookRotation(away);
        }
        if (!daylight || !crown || ending || !Camera.main) return;
        var cam = Camera.main.transform;
        bool desktopTrigger = !UnityEngine.XR.XRSettings.isDeviceActive && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked;
        bool pressE = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
        if (Vector3.Distance(cam.position,crown.position)<2.4f &&
            Vector3.Angle(cam.forward,crown.position-cam.position)<25 &&
            (pressE || desktopTrigger))
        {
            BeginEnding();
        }
    }

    void BeginEnding()
    {
        if (!ending) StartCoroutine(End());
    }

    IEnumerator End()
    {
        ending = true;
        OverlayActive=true;
        crown.GetComponent<Collider>().enabled=false;
        var start=crown.position;
        var rotation=crown.rotation;
        for(float elapsed=0;elapsed<4.8f;elapsed+=Time.deltaTime)
        {
            presence.Cradle(crown,Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/.8f)),start,rotation);
            yield return null;
        }
        var cam = Camera.main;
        if (!cam) yield break;
        var canvas = new GameObject("Curtain call",typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.transform.SetParent(cam.transform,false);
        canvas.transform.localPosition = Vector3.forward*(cam.nearClipPlane+.025f);
        canvas.transform.localScale = Vector3.one*(canvas.transform.localPosition.z*.002f);
        var panel = new GameObject("Fade",typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
        panel.transform.SetParent(canvas.transform,false);
        panel.rectTransform.sizeDelta = new Vector2(10000,10000);
        for (float t=0;t<1;t+=Time.deltaTime/2)
        {
            presence.Cradle(crown,1,start,rotation);
            panel.color = new Color(0,0,0,t);
            yield return null;
        }
        panel.color = Color.black;
        crown.gameObject.SetActive(false);
        presence.HideVisitor();
        canvas.transform.localPosition=Vector3.forward*.85f;
        canvas.transform.localScale=Vector3.one*.0012f;
        var words = new GameObject("Final words",typeof(UnityEngine.UI.Text)).GetComponent<UnityEngine.UI.Text>();
        words.transform.SetParent(canvas.transform,false);
        words.rectTransform.sizeDelta = new Vector2(600,180);
        words.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        words.fontSize = 26;
        words.alignment = TextAnchor.MiddleCenter;
        words.text = "At dawn, someone stayed to listen.";
        music.spatialBlend = 0;
        music.PlayOneShot(Resources.Load<AudioClip>("TheaterFinalNote"));
        yield return new WaitForSeconds(5);
        words.text = "";
        yield return new WaitForSeconds(1);
        words.text = "Phi Nang Rum\n\nLouane Bolzer and Quentin Moenner";
        yield return new WaitForSeconds(3);
        var button=new GameObject("Replay experience",typeof(RectTransform),typeof(TheaterReplayButton));
        var pill=button.GetComponent<TheaterReplayButton>();
        button.transform.SetParent(canvas.transform,false);
        button.transform.localPosition=new Vector3(0,-95,-8);
        pill.rectTransform.sizeDelta=new Vector2(192,52);
        Color ivory=new Color(.94f,.90f,.80f);
        pill.color=ivory;
        button.AddComponent<BoxCollider>().size=new Vector3(192,52,5);
        var replay=button.AddComponent<XRSimpleInteractable>();
        replay.hoverEntered.AddListener(args=>pill.color=Color.white);
        replay.hoverExited.AddListener(args=>pill.color=ivory);
        replay.selectEntered.AddListener(args=>Replay());
        var label=Instantiate(words,canvas.transform);
        label.transform.localPosition=new Vector3(0,-95,-14);
        label.fontSize=23;
        label.text="Replay";
        label.color=Color.black;
        ReplayMenuActive = true;
        while(true)
        {
            if(Keyboard.current!=null && Keyboard.current.enterKey.wasPressedThisFrame) {Replay();yield break;}
            if(Mouse.current!=null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                var ray=cam.ScreenPointToRay(Mouse.current.position.ReadValue());
                if(button.GetComponent<Collider>().Raycast(ray,out _,3)){Replay();yield break;}
            }
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
            yield return null;
        }
    }

    bool replaying;
    void Replay()
    {
        if(replaying)return;
        replaying=true;
        SceneManager.LoadSceneAsync("SampleScene");
    }

    void OnDestroy()
    {
        ClearPerformanceFog();
        if (dancer) { dancer.loopPointReached -= CompleteDance; dancer.errorReceived -= VideoError; }
        if (gold) Destroy(gold);
    }
}
