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
        music = gameObject.AddComponent<AudioSource>();
        music.clip = Resources.Load<AudioClip>("TheaterBells");
        music.loop = true;
        music.spatialBlend = 1;
        music.rolloffMode = AudioRolloffMode.Linear;
        music.minDistance = 2;
        music.maxDistance = dancer ? 55 : 28;
        music.volume = dancer ? .55f : .32f;
        music.Play();
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(.13f,.16f,.21f);
        RenderSettings.fogDensity = dancer ? .028f : .014f;
        if (!dancer) yield break;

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
        var fade = new MaterialPropertyBlock();
        float opacity = screen.sharedMaterial.GetFloat("_GhostOpacity");
        float halo = screen.sharedMaterial.GetFloat("_HaloOpacity");
        for (float t = 0; t < 1; t += Time.deltaTime / 4)
        {
            fade.SetFloat("_GhostOpacity", opacity*(1-t));
            fade.SetFloat("_HaloOpacity", halo*(1-t));
            screen.SetPropertyBlock(fade);
            RenderSettings.fogDensity = Mathf.Lerp(.055f,.085f,t);
            yield return null;
        }
        screen.enabled = false;
        dancer.Stop();
        var deck = GameObject.Find("Stage deck").GetComponent<Collider>().bounds;
        var stageLights = FindObjectsByType<Light>();
        var levels = System.Array.ConvertAll(stageLights, light => light.intensity);
        var sun = new GameObject("Dawn sunlight").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1,.79f,.58f);
        var night = RenderSettings.fogColor;
        for (float elapsedDawn = 0; ; elapsedDawn += Time.deltaTime)
        {
            float t = Mathf.SmoothStep(0,1,elapsedDawn / 14);
            sun.transform.rotation = Quaternion.Euler(4 + 30*t,-55,0);
            sun.intensity = 1.15f*t;
            RenderSettings.fogDensity = Mathf.Lerp(.085f,.008f,t);
            RenderSettings.fogColor = Color.Lerp(night,new Color(.78f,.69f,.57f),t);
            for (int i=0;i<stageLights.Length;i++)
                if (stageLights[i]) stageLights[i].intensity = levels[i]*(1-t);
            if (t >= 1) break;
            yield return null;
        }
        BuildCrown(new Vector3(deck.center.x,deck.max.y+.012f,deck.center.z));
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
        grab.selectEntered.AddListener(args => BeginEnding());
    }

    void Update()
    {
        if (!crown || ending || !Camera.main) return;
        var cam = Camera.main.transform;
        if (Vector3.Distance(cam.position,crown.position)<2.4f &&
            Vector3.Angle(cam.forward,crown.position-cam.position)<25 &&
            Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            crown.SetParent(cam);
            crown.localPosition = new Vector3(.18f,-.21f,.45f);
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
        words.text = "The Last Performance\n\nEnd Credits\n\nThank you for listening.";
    }

    void OnDestroy()
    {
        if (dancer) { dancer.loopPointReached -= CompleteDance; dancer.errorReceived -= VideoError; }
        if (gold) Destroy(gold);
    }
}
