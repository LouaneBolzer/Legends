using UnityEngine;
using UnityEngine.XR;
using Unity.XR.CoreUtils;

public sealed class TheaterPresence : MonoBehaviour
{
    public Transform RightHand => hands[1];
    readonly Transform[] hands = new Transform[2], upper = new Transform[2], lower = new Transform[2];
    readonly AudioClip[] contacts = new AudioClip[3];
    Transform head, body;
    MeshRenderer[] cradleRenderers;
    AudioSource steps;
    Vector3 previous;
    float distance;
    int stepIndex;
    Material jacket, trousers, leather, skin;

    static Material Finish(Color color)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.color = color;
        material.SetFloat("_Smoothness",.19f);
        return material;
    }

    static Transform Model(string name, Transform parent, Material material)
    {
        var model = Instantiate(Resources.Load<GameObject>(name),parent,false);
        foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            renderer.sharedMaterial=material;
        return model.transform;
    }

    public void Setup(Camera camera,bool interior)
    {
        head=camera.transform;
        var rig=FindAnyObjectByType<XROrigin>();
        jacket=Finish(new Color(.22f,.19f,.15f));
        trousers=Finish(new Color(.13f,.15f,.14f));
        leather=Finish(new Color(.12f,.077f,.052f));
        skin=Finish(new Color(.57f,.37f,.26f));
        body=new GameObject("Visitor silhouette").transform;
        body.SetParent(transform,false);
        Model("VisitorJacket",body,jacket);
        Model("VisitorTrousers",body,trousers);
        Model("VisitorBoots",body,leather);
        for(int i=0;i<2;i++)
        {
            string side=i==0?"Left":"Right";
            Transform track=null;
            if(rig && XRSettings.isDeviceActive)
                foreach(var child in rig.GetComponentsInChildren<Transform>(true))
                    if(child.name==side+" Controller"){track=child;break;}
            hands[i]=new GameObject(side+" wrist").transform;
            hands[i].SetParent(track?track:head,false);
            if(!track) hands[i].localPosition=new Vector3(i==0?-.19f:.19f,-.27f,.32f);
            var hand=Model("Visitor"+side,hands[i],skin);
            string prefix=i==0?"L_":"R_";
            Transform wrist=null,index=null,middle=null,little=null;
            foreach(var joint in hand.GetComponentsInChildren<Transform>())
            {
                if(joint.name.EndsWith(prefix+"Wrist"))wrist=joint;
                if(joint.name.EndsWith(prefix+"IndexProximal"))index=joint;
                if(joint.name.EndsWith(prefix+"MiddleTip"))middle=joint;
                if(joint.name.EndsWith(prefix+"LittleProximal"))little=joint;
            }
            if(wrist && middle && index)
            {
                Vector3 forward=middle.position-wrist.position;
                Vector3 across=(little?index.position-little.position:index.position-middle.position)*(i==0?1:-1);
                var basis=Quaternion.LookRotation(forward,Vector3.Cross(forward,across));
                hand.rotation=hands[i].rotation*Quaternion.Inverse(basis)*hand.rotation;
                hand.localScale*=.177f/Mathf.Max(.001f,forward.magnitude);
                hand.position+=hands[i].position-wrist.position;
            }
            upper[i]=Model("VisitorSleeve",transform,jacket);
            lower[i]=Model("VisitorSleeve",transform,jacket);
        }
        var ambience=gameObject.AddComponent<AudioSource>();
        ambience.clip=Resources.Load<AudioClip>("TheaterRoomTone");
        ambience.loop=true;
        ambience.volume=interior?.085f:.115f;
        ambience.Play();
        if(!interior)
        {
            var insects=gameObject.AddComponent<AudioSource>();
            insects.clip=Resources.Load<AudioClip>("GardenNight");
            insects.loop=true;
            insects.volume=.035f;
            insects.Play();
        }
        steps=gameObject.AddComponent<AudioSource>();
        steps.volume=interior?.18f:.15f;
        for(int i=0;i<contacts.Length;i++)contacts[i]=Resources.Load<AudioClip>("VisitorStep"+i);
        previous=head.position;
    }

    public void Cradle(Transform crown,float t,Vector3 start,Quaternion rotation)
    {
        var upright=Quaternion.Euler(0,head.eulerAngles.y,0);
        // Keep the entire upright headdress in front of the eyes even when looking steeply down.
        Vector3 target=head.position+upright*new Vector3(0,-.36f,.56f);
        crown.SetPositionAndRotation(Vector3.Lerp(start,target,t),Quaternion.Slerp(rotation,upright,t));
        // An XR user may lean directly over the pickup. Suppress only the crown mesh
        // while its swept volume enters the stereo near field.
        if(cradleRenderers==null)cradleRenderers=crown.GetComponentsInChildren<MeshRenderer>();
        Vector3 nearest=crown.position+Vector3.up*Mathf.Clamp(head.position.y-crown.position.y,0,.42f);
        bool nearEyes=(head.position-nearest).sqrMagnitude<.27f*.27f;
        foreach(var renderer in cradleRenderers)renderer.forceRenderingOff=nearEyes;
        for(int i=0;i<2;i++)
        {
            float side=i==0?-1:1;
            var hand=hands[i];
            hand.position=Vector3.Lerp(hand.position,crown.TransformPoint(new Vector3(side*.115f,-.012f,-.055f)),t);
            hand.rotation=Quaternion.Slerp(hand.rotation,upright*Quaternion.Euler(-12,-side*38,side*152),t);
        }
    }

    static void Sleeve(Transform sleeve,Vector3 from,Vector3 to,float width)
    {
        sleeve.position=from;
        sleeve.up=to-from;
        sleeve.localScale=new Vector3(width,Vector3.Distance(from,to),width);
    }

    void LateUpdate()
    {
        if(!head)return;
        body.rotation=Quaternion.Euler(0,head.eulerAngles.y,0);
        body.position=head.position-body.forward*.12f;
        for(int i=0;i<2;i++)
        {
            float side=i==0?-1:1;
            var shoulder=body.TransformPoint(new Vector3(side*.19f,-.23f,0));
            var wrist=hands[i].position;
            var elbow=Vector3.Lerp(shoulder,wrist,.48f)+body.TransformVector(new Vector3(side*.055f,-.135f,-.06f));
            Sleeve(upper[i],shoulder,elbow,1);
            Sleeve(lower[i],elbow,wrist,.8f);
        }
        float delta=Vector3.ProjectOnPlane(head.position-previous,Vector3.up).magnitude;
        previous=head.position;
        if(delta<.45f)distance+=delta;
        if(distance>.78f){distance=0;steps.pitch=Random.Range(.95f,1.04f);steps.PlayOneShot(contacts[stepIndex++%contacts.Length]);}
    }

    public void HideVisitor()
    {
        foreach(var hand in hands)hand.gameObject.SetActive(false);
        gameObject.SetActive(false);
    }
    void OnDestroy(){Destroy(jacket);Destroy(trousers);Destroy(leather);Destroy(skin);}
}
