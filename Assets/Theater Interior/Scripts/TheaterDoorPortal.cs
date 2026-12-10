using System.Collections;
using UnityEngine.InputSystem;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(XRSimpleInteractable))]
[DisallowMultipleComponent]
public sealed class TheaterDoorPortal : MonoBehaviour
{
    [SerializeField] private string destinationScene;
    [SerializeField] private Transform arrival;

    private XRSimpleInteractable interactable;
    private Transform head;
    private static bool loading;
    public static bool IsTransitioning => loading;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetLoading()
    {
        SceneManager.sceneLoaded -= PlacePlayerOnArrival;
        loading = false;
    }

    private void Awake() => interactable = GetComponent<XRSimpleInteractable>();

    private void OnEnable() => interactable.selectEntered.AddListener(OnSelected);

    private void OnDisable() => interactable.selectEntered.RemoveListener(OnSelected);

    private void Start()
    {
        var rig = FindAnyObjectByType<XROrigin>();
        if (Camera.main) head=Camera.main.transform;
        else if (rig && rig.Camera) head = rig.Camera.transform;
    }

    private void Update()
    {
        if (loading || TheaterStory.OverlayActive || !head) return;
        bool clicked = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked;
        bool pressedE = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
        if (!clicked && !pressedE) return;
        var ray = new Ray(head.position, head.forward);
        if (GetComponent<Collider>().Raycast(ray, out _, 3.5f)) Travel();
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        if (head && (head.position - (transform.position + Vector3.up * 1.4f)).sqrMagnitude <= 9f)
            Travel();
    }

    private void Travel()
    {
        if (loading || TheaterStory.OverlayActive || !Application.CanStreamedLevelBeLoaded(destinationScene)) return;

        loading = true;
        StartCoroutine(PassThrough());
    }

    IEnumerator PassThrough()
    {
        Transform hinge=null;
        var exterior=GameObject.Find("Right entrance door (ajar)");
        if(exterior) hinge=exterior.transform;
        if(!hinge)
        {
            var pivot=new GameObject("Door hinge").transform;
            pivot.SetParent(transform,false);
            pivot.localPosition=new Vector3(1.09f,0,.07f);
            var pieces=GetComponentsInChildren<MeshRenderer>();
            foreach(var part in pieces)
            {
                var point=transform.InverseTransformPoint(part.bounds.center);
                if(point.x>0 && point.x<1.1f && point.y<2.55f)
                    part.transform.SetParent(pivot,true);
            }
            hinge=pivot;
        }
        var rig=head.GetComponentInParent<XROrigin>();
        var desktop=head.GetComponentInParent<FirstPersonPlayer>();
        var mover=rig?rig.transform:(desktop?desktop.transform:null);
        var start=mover?mover.position:Vector3.zero;
        var delta=transform.position-head.position;
        delta.y=0;
        var advance=Vector3.ClampMagnitude(delta,1.8f)+delta.normalized*.32f;
        var avatar=FindAnyObjectByType<TheaterPresence>();
        var hand=avatar?avatar.RightHand:null;
        bool reach=hand && hand.parent==head;
        var rest=reach?hand.localPosition:Vector3.zero;
        var handle=hinge.Find("Bronze pull handle");
        var rotation=hinge.localRotation;
        var veil=TheaterVeil.Create(head.GetComponent<Camera>());
        for(float t=0;t<1;t+=Time.deltaTime/1.6f)
        {
            hinge.localRotation=rotation*Quaternion.Euler(0,76*Mathf.SmoothStep(0,1,Mathf.Clamp01(t*1.6f)),0);
            if(reach)
            {
                Vector3 target=handle?handle.position:transform.TransformPoint(new Vector3(.14f,1.3f,.04f));
                var offset=Vector3.ClampMagnitude(head.InverseTransformPoint(target)-rest,.40f);
                hand.localPosition=rest+offset*Mathf.Sin(Mathf.PI*t);
            }
            if(mover) mover.position=start+advance*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.25f,1,t));
            veil.Tint(Color.black,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.60f,1,t)));
            yield return null;
        }
        veil.Tint(Color.black,1);
        SceneManager.sceneLoaded += PlacePlayerOnArrival;
        if (SceneManager.LoadSceneAsync(destinationScene, LoadSceneMode.Single) == null)
        {
            SceneManager.sceneLoaded -= PlacePlayerOnArrival;
            loading = false;
        }
    }

    private static void PlacePlayerOnArrival(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= PlacePlayerOnArrival;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (!root.TryGetComponent<TheaterDoorPortal>(out var portal) || !portal.arrival) continue;
            var rig = FindAnyObjectByType<XROrigin>();
            if (rig)
            {
                var controller = rig.GetComponent<CharacterController>();
                bool restoreController = controller && controller.enabled;
                if (restoreController) controller.enabled = false;
                rig.transform.SetPositionAndRotation(portal.arrival.position, portal.arrival.rotation);
                if (rig.Camera)
                {
                    Vector3 horizontalHeadOffset = rig.Camera.transform.position - rig.transform.position;
                    horizontalHeadOffset.y = 0;
                    rig.transform.position -= horizontalHeadOffset;
                }
                if (restoreController) controller.enabled = true;
            }
            break;
        }
        loading = false;
    }
}
