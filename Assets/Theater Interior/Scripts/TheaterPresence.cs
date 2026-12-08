using UnityEngine;
using UnityEngine.XR;
using Unity.XR.CoreUtils;

public sealed class TheaterPresence : MonoBehaviour
{
    public Transform RightHand {get; private set;}
    Transform head;
    AudioSource steps;
    Vector3 previous;
    float distance;
    public void Setup(Camera camera,bool interior)
    {
        head = camera.transform;
        var rig = FindAnyObjectByType<XROrigin>();
        Transform track = null;
        if (rig && XRSettings.isDeviceActive)
            foreach(var child in rig.GetComponentsInChildren<Transform>(true))
                if(child.name == "Right Controller") {track=child;break;}
        var rightAnchor = new GameObject("Right hand anchor").transform;
        rightAnchor.SetParent(track?track:head,false);
        rightAnchor.localPosition = track?Vector3.zero:new Vector3(.19f,-.24f,.42f);
        RightHand = rightAnchor;
        var ambience=gameObject.AddComponent<AudioSource>();
        ambience.clip=Resources.Load<AudioClip>(interior?"HallWind":"GardenNight");
        ambience.loop=true;
        ambience.volume=interior?.17f:.34f;
        ambience.Play();
        steps=gameObject.AddComponent<AudioSource>();
        steps.clip=Resources.Load<AudioClip>("TheaterFootstep");
        previous=head.position;
    }

    void LateUpdate()
    {
        if(!head) return;
        float delta=Vector3.ProjectOnPlane(head.position-previous,Vector3.up).magnitude;
        previous=head.position;
        if(delta<.5f) distance+=delta;
        if(distance>.78f){distance=0;steps.pitch=Random.Range(.92f,1.08f);steps.Play();}
    }
}
