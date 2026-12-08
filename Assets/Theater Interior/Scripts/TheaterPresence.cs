using UnityEngine;
using UnityEngine.XR;
using Unity.XR.CoreUtils;

public sealed class TheaterPresence : MonoBehaviour
{
    public Transform RightHand {get; private set;}
    Transform torso;
    Transform head;
    AudioSource steps;
    Vector3 previous;
    float distance;
    Material skin,cloth;
    public void Setup(Camera camera,bool interior)
    {
        head = camera.transform;
        var rig = FindAnyObjectByType<XROrigin>();
        skin = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        skin.color = new Color(.56f,.33f,.22f);
        cloth = new Material(skin);
        cloth.color = new Color(.12f,.16f,.18f);
        torso = Shape("Coat",transform,Vector3.zero,new Vector3(.38f,.54f,.22f),cloth);
        foreach (int side in new[]{-1,1})
        {
            Transform track = null;
            if (rig && XRSettings.isDeviceActive)
                foreach(var child in rig.GetComponentsInChildren<Transform>(true))
                    if(child.name == (side<0?"Left Controller":"Right Controller")) {track=child;break;}
            var hand = new GameObject(side<0?"Left hand":"Right hand").transform;
            hand.SetParent(track?track:head,false);
            hand.localPosition = track?Vector3.zero:new Vector3(side*.19f,-.24f,.42f);
            Shape("Palm",hand,Vector3.zero,new Vector3(.085f,.046f,.105f),skin);
            for(int i=0;i<4;i++)
                Shape("Finger",hand,new Vector3((i-1.5f)*.019f,-.008f,.063f),new Vector3(.018f,.024f,.062f-Mathf.Abs(i-1)*.008f),skin);
            Shape("Thumb",hand,new Vector3(-side*.045f,-.005f,.023f),new Vector3(.032f,.028f,.055f),skin);
            Shape("Sleeve",hand,new Vector3(0,0,-.10f),new Vector3(.086f,.08f,.18f),cloth);
            if(side>0) RightHand=hand;
        }
        var ambience=gameObject.AddComponent<AudioSource>();
        ambience.clip=Resources.Load<AudioClip>(interior?"HallWind":"GardenNight");
        ambience.loop=true;
        ambience.volume=interior?.17f:.34f;
        ambience.Play();
        steps=gameObject.AddComponent<AudioSource>();
        steps.clip=Resources.Load<AudioClip>("TheaterFootstep");
        previous=head.position;
    }

    static Transform Shape(string label,Transform parent,Vector3 pos,Vector3 scale,Material material)
    {
        var part=GameObject.CreatePrimitive(PrimitiveType.Sphere);
        part.name=label;
        part.transform.SetParent(parent,false);
        part.transform.localPosition=pos;
        part.transform.localScale=scale;
        part.GetComponent<Collider>().enabled=false;
        Destroy(part.GetComponent<Collider>());
        part.GetComponent<Renderer>().sharedMaterial=material;
        return part.transform;
    }

    void LateUpdate()
    {
        if(!head) return;
        torso.rotation=Quaternion.Euler(0,head.eulerAngles.y,0);
        torso.position=head.position-Vector3.up*.48f-torso.forward*.10f;
        float delta=Vector3.ProjectOnPlane(head.position-previous,Vector3.up).magnitude;
        previous=head.position;
        if(delta<.5f) distance+=delta;
        if(distance>.78f){distance=0;steps.pitch=Random.Range(.92f,1.08f);steps.Play();}
    }
    void OnDestroy(){if(skin) Destroy(skin);if(cloth) Destroy(cloth);}
}
