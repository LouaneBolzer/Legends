using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public sealed class TheaterStory : MonoBehaviour
{
    AudioSource music;
    VideoPlayer dancer;
    bool finished;
    bool ending;
    Transform crown;
    Material gold;
    TheaterPresence presence;
    Camera viewer;
    bool daylight;
    public static bool OverlayActive {get; private set;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOverlay() => OverlayActive=false;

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
        if (dancer) dancer.Play();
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
        RenderSettings.fogColor = new Color(.13f,.16f,.21f);
        RenderSettings.fogDensity = dancer ? .028f : .014f;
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
        dancer.isLooping = false;
        dancer.loopPointReached += CompleteDance;
        dancer.errorReceived += VideoError;
        float elapsed = 0;
        while (!finished)
        {
            elapsed += Time.deltaTime;
            RenderSettings.fogDensity = Mathf.Lerp(.028f,.055f,Mathf.Clamp01(elapsed / Mathf.Max(1,(float)dancer.length)));
            if (elapsed > (dancer.length > 0 ? dancer.length + 12 : 90)) break;
            yield return null;
        }
        music.Stop();
        yield return new WaitForSeconds(3);
        var screen = GetComponent<Renderer>();
        var fog=TheaterVeil.Create(viewer);
        Color fogColor=RenderSettings.fogColor;
        for(float t=0;t<1;t+=Time.deltaTime/5)
        {
            float density=Mathf.SmoothStep(0,1,t);
            RenderSettings.fogDensity=Mathf.Lerp(.055f,.45f,density);
            fog.Tint(fogColor,density);
            yield return null;
        }
        fog.Tint(fogColor,1);
        yield return null;
        screen.enabled=false;
        dancer.Stop();
        var deck=GameObject.Find("Stage deck").GetComponent<Collider>().bounds;
        BuildCrown(new Vector3(transform.position.x,deck.max.y+.012f,transform.position.z));
        crown.GetComponent<XRGrabInteractable>().enabled=false;
        yield return new WaitForSeconds(1);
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
        var ambient=RenderSettings.ambientLight;
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
        var night = RenderSettings.fogColor;
        for (float elapsedDawn = 0; ; elapsedDawn += Time.deltaTime)
        {
            float t = Mathf.SmoothStep(0,1,elapsedDawn / 14);
            sun.transform.rotation = Quaternion.Euler(4 + 30*t,-55,0);
            sun.intensity = 1.45f*t;
            RenderSettings.ambientLight=Color.Lerp(ambient,new Color(.72f,.67f,.60f),t);
            fog.Tint(Color.Lerp(night,new Color(.85f,.74f,.60f),t),1-t);
            foreach(var beam in windows)
            {
                beam.transform.rotation=Quaternion.LookRotation(new Vector3(-1,-.12f-.55f*t,.23f));
                beam.intensity=8*t;
                beam.transform.parent.GetComponent<Renderer>().sharedMaterial.color=Color.Lerp(night,new Color(1,.86f,.66f),t);
            }
            RenderSettings.fogDensity = Mathf.Lerp(.45f,.008f,t);
            RenderSettings.fogColor = Color.Lerp(night,new Color(.78f,.69f,.57f),t);
            for (int i=0;i<stageLights.Length;i++)
                if (stageLights[i]) stageLights[i].intensity = levels[i]*(1-t);
            if (t >= 1) break;
            yield return null;
        }
        Destroy(fog.gameObject);
        daylight=true;
        crown.GetComponent<XRGrabInteractable>().enabled=true;
    }

    void CompleteDance(VideoPlayer source) => finished = true;
    void VideoError(VideoPlayer source,string message) => finished = true;

    void BuildCrown(Vector3 location)
    {
        crown = new GameObject("Golden chada").transform;
        crown.position = location;
        gold = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        gold.color = new Color(.95f,.59f,.13f);
        gold.SetFloat("_Metallic",.52f);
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
        box.center = Vector3.up*.21f;
        box.size = new Vector3(.3f,.42f,.3f);
        var body = crown.gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        var grab = crown.gameObject.AddComponent<XRGrabInteractable>();
        grab.colliders.Clear();
        grab.colliders.Add(box);
        Transform lastGrip=null;
        grab.selectEntered.AddListener(args =>
        {
            lastGrip=args.interactorObject.GetAttachTransform(grab);
            BeginEnding();
        });
        grab.selectExited.AddListener(args =>
        {
            if(ending && lastGrip && crown && !grab.isSelected)
            {
                body.isKinematic=true;
                crown.SetParent(lastGrip,true);
                crown.localPosition=Vector3.zero;
            }
        });
    }

    void Update()
    {
        if(dancer && viewer && GetComponent<Renderer>().enabled)
        {
            Vector3 away=Vector3.ProjectOnPlane(transform.position-viewer.transform.position,Vector3.up);
            if(away.sqrMagnitude>.001f) transform.rotation=Quaternion.LookRotation(away);
        }
        if (!daylight || !crown || ending || !Camera.main) return;
        var cam = Camera.main.transform;
        if (Vector3.Distance(cam.position,crown.position)<2.4f &&
            Vector3.Angle(cam.forward,crown.position-cam.position)<25 &&
            Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            crown.SetParent(presence.RightHand);
            crown.localPosition = new Vector3(0,.022f,.015f);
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
        yield return new WaitForSeconds(4);
        var cam = Camera.main;
        if (!cam) yield break;
        var canvas = new GameObject("Curtain call",typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.transform.SetParent(cam.transform,false);
        canvas.transform.localPosition = Vector3.forward*Mathf.Max(.5f,cam.nearClipPlane+.1f);
        canvas.transform.localScale = Vector3.one*.001f;
        var panel = new GameObject("Fade",typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
        panel.transform.SetParent(canvas.transform,false);
        panel.rectTransform.sizeDelta = new Vector2(10000,10000);
        for (float t=0;t<1;t+=Time.deltaTime/2)
        {
            panel.color = new Color(0,0,0,t);
            yield return null;
        }
        panel.color = Color.black;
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
        var button=GameObject.CreatePrimitive(PrimitiveType.Cube);
        button.name="Replay experience";
        button.transform.SetParent(canvas.transform,false);
        button.transform.localPosition=new Vector3(0,-95,-8);
        button.transform.localScale=new Vector3(210,50,5);
        var replay=button.AddComponent<XRSimpleInteractable>();
        replay.selectEntered.AddListener(args=>Replay());
        var label=Instantiate(words,canvas.transform);
        label.transform.localPosition=new Vector3(0,-95,-14);
        label.text="Replay";
        label.color=Color.black;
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
        if (dancer) { dancer.loopPointReached -= CompleteDance; dancer.errorReceived -= VideoError; }
        if (gold) Destroy(gold);
    }
}
