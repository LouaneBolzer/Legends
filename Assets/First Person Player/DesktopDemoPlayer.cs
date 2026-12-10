using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Enables keyboard-and-mouse PC demo playback on top of the existing XR Origin
/// without modifying VR headset scenes, prefabs, or Quest 3S controls.
/// Automatically stays inactive whenever XR/mobile hardware is active.
/// </summary>
[DisallowMultipleComponent]
public sealed class DesktopDemoPlayer : MonoBehaviour
{
    private const float WalkSpeed = 3.5f;
    private const float SprintSpeed = 6.0f;
    private const float JumpHeight = 1.15f;
    private const float MouseSensitivity = 0.12f;
    private const float DesktopEyeHeight = 1.56f;
    private const float DoorInteractDistance = 3.5f;
    private const float CrownInteractDistance = 2.4f;

    private XROrigin xrOrigin;
    private CharacterController controller;
    private Transform viewTransform;
    private Transform cameraOffset;

    private TrackedPoseDriver poseDriver;
    private bool poseDriverWasEnabled;
    private XRInputModalityManager modalityManager;
    private bool modalityWasEnabled;
    private GameObject locomotionRoot;
    private bool locomotionWasActive;
    private readonly List<(GameObject obj, bool wasActive)> hiddenRigObjects = new();
    private float savedCameraOffsetY;

    private Vector3 spawnPosition;
    private Quaternion spawnRotation;
    private float yaw;
    private float pitch;
    private float verticalSpeed;
    private bool skipNextMouseDelta;
    private bool showControls = true;
    private bool vrSuspended;

    private string interactionPrompt;
    private TheaterDoorPortal[] portals;
    private Transform crownTransform;
    private XRGrabInteractable crownGrab;

    private Texture2D pixelTexture;
    private Texture2D bgTexture;
    private GUIStyle hintStyle;
    private GUIStyle promptStyle;

    private static bool ShouldUseDesktopMode()
    {
        return !Application.isMobilePlatform
            && !XRSettings.isDeviceActive
            && FindAnyObjectByType<XRDeviceSimulator>() == null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!ShouldUseDesktopMode())
            return;

        if (FindAnyObjectByType<FirstPersonPlayer>() != null || FindAnyObjectByType<DesktopDemoPlayer>() != null)
            return;

        XROrigin rig = FindAnyObjectByType<XROrigin>();
        if (rig == null)
            return;

        rig.gameObject.AddComponent<DesktopDemoPlayer>();
    }

    private void Awake()
    {
        if (!ShouldUseDesktopMode())
        {
            Destroy(this);
            return;
        }

        xrOrigin = GetComponent<XROrigin>();
        controller = GetComponent<CharacterController>();
        if (controller == null)
            controller = gameObject.AddComponent<CharacterController>();

        Camera cam = xrOrigin != null && xrOrigin.Camera != null ? xrOrigin.Camera : Camera.main;
        viewTransform = cam != null ? cam.transform : null;
        cameraOffset = xrOrigin != null && xrOrigin.CameraFloorOffsetObject != null
            ? xrOrigin.CameraFloorOffsetObject.transform
            : (viewTransform != null ? viewTransform.parent : null);

        SuspendVRForDesktop();
    }

    private void Start()
    {
        if (!ShouldUseDesktopMode())
        {
            RestoreVR();
            Destroy(this);
            return;
        }

        float initialRootPitch = Mathf.DeltaAngle(0f, transform.eulerAngles.x);
        float initialCamPitch = viewTransform != null ? Mathf.DeltaAngle(0f, viewTransform.localEulerAngles.x) : 0f;
        yaw = transform.eulerAngles.y;
        pitch = Mathf.Clamp(initialRootPitch + initialCamPitch, -80f, 80f);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (viewTransform != null)
            viewTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);

        spawnPosition = transform.position;
        spawnRotation = transform.rotation;
        portals = FindObjectsByType<TheaterDoorPortal>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

        if (!TheaterStory.ReplayMenuActive)
            SetCursorLocked(true);
    }

    private void OnDestroy()
    {
        RestoreVR();
        if (Cursor.lockState == CursorLockMode.Locked)
            SetCursorLocked(false);
        if (pixelTexture != null)
            Destroy(pixelTexture);
        if (bgTexture != null)
            Destroy(bgTexture);
    }

    private void Update()
    {
        if (!ShouldUseDesktopMode())
        {
            RestoreVR();
            SetCursorLocked(false);
            Destroy(this);
            return;
        }

        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;

        if (keyboard != null && keyboard.hKey.wasPressedThisFrame)
            showControls = !showControls;

        HandleCursorState(keyboard, mouse);

        if (TheaterStory.ReplayMenuActive || TheaterDoorPortal.IsTransitioning)
        {
            interactionPrompt = null;
            return;
        }

        UpdateLook(mouse);
        UpdateMovement(keyboard);
        UpdateInteractionPrompt();
    }

    private void HandleCursorState(Keyboard keyboard, Mouse mouse)
    {
        if (TheaterStory.ReplayMenuActive)
        {
            if (Cursor.lockState != CursorLockMode.None)
                SetCursorLocked(false);
            return;
        }

        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            SetCursorLocked(false);
        else if (Cursor.lockState != CursorLockMode.Locked && mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            SetCursorLocked(true);
            skipNextMouseDelta = true;
        }
    }

    private void UpdateLook(Mouse mouse)
    {
        if (Cursor.lockState != CursorLockMode.Locked || mouse == null || viewTransform == null)
            return;

        if (skipNextMouseDelta)
        {
            skipNextMouseDelta = false;
            return;
        }

        Vector2 delta = mouse.delta.ReadValue() * MouseSensitivity;
        if (delta.sqrMagnitude <= 0f)
            return;

        yaw = transform.eulerAngles.y + delta.x;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        pitch = Mathf.Clamp(pitch - delta.y, -80f, 80f);
        viewTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    private void UpdateMovement(Keyboard keyboard)
    {
        if (controller == null || !controller.enabled)
            return;

        Vector2 input = Vector2.zero;
        bool sprinting = false;
        bool jumpPressed = false;
        bool canControl = keyboard != null && (Cursor.lockState == CursorLockMode.Locked || !TheaterStory.OverlayActive);
        if (canControl)
        {
            // Support both AZERTY (ZQSD) and QWERTY (WASD) plus arrow keys.
            float forward = (keyboard.wKey.isPressed || keyboard.zKey.isPressed || keyboard.upArrowKey.isPressed) ? 1f : 0f;
            float backward = (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) ? 1f : 0f;
            float right = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) ? 1f : 0f;
            float left = (keyboard.aKey.isPressed || keyboard.qKey.isPressed || keyboard.leftArrowKey.isPressed) ? 1f : 0f;
            input = Vector2.ClampMagnitude(new Vector2(right - left, forward - backward), 1f);
            sprinting = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            jumpPressed = keyboard.spaceKey.wasPressedThisFrame;
        }

        if (controller.isGrounded && verticalSpeed < 0f)
            verticalSpeed = -2f;

        if (jumpPressed && controller.isGrounded)
            verticalSpeed = Mathf.Sqrt(-2f * Physics.gravity.y * JumpHeight);
        else
            verticalSpeed += Physics.gravity.y * Time.deltaTime;

        float speed = sprinting ? SprintSpeed : WalkSpeed;
        Vector3 velocity = (transform.right * input.x + transform.forward * input.y) * speed;
        velocity.y = verticalSpeed;
        controller.Move(velocity * Time.deltaTime);

        if (transform.position.y < -8f)
            ResetToSpawn();
    }

    private void UpdateInteractionPrompt()
    {
        interactionPrompt = null;
        if (TheaterStory.OverlayActive || viewTransform == null)
            return;

        Ray ray = new Ray(viewTransform.position, viewTransform.forward);
        if (portals != null)
        {
            foreach (TheaterDoorPortal portal in portals)
            {
                if (portal == null || !portal.isActiveAndEnabled)
                    continue;
                Collider col = portal.GetComponent<Collider>();
                if (col != null && col.Raycast(ray, out _, DoorInteractDistance))
                {
                    bool leavingInterior = SceneManager.GetActiveScene().name == "TheaterInterior";
                    interactionPrompt = leavingInterior
                        ? "Clic gauche / E : Sortir du théâtre"
                        : "Clic gauche / E : Entrer dans le théâtre";
                    return;
                }
            }
        }

        if (crownTransform == null)
        {
            GameObject crownGo = GameObject.Find("Golden chada");
            if (crownGo != null)
            {
                crownTransform = crownGo.transform;
                crownGrab = crownGo.GetComponent<XRGrabInteractable>();
            }
        }

        if (crownTransform != null && crownGrab != null && crownGrab.enabled)
        {
            Vector3 toCrown = crownTransform.position - viewTransform.position;
            if (toCrown.magnitude < CrownInteractDistance && Vector3.Angle(viewTransform.forward, toCrown) < 25f)
                interactionPrompt = "Clic gauche / E : Saisir la couronne";
        }
    }

    private void OnGUI()
    {
        if (!ShouldUseDesktopMode() || TheaterStory.OverlayActive || TheaterDoorPortal.IsTransitioning || TheaterStory.ReplayMenuActive)
            return;

        EnsureGuiStyles();

        if (Cursor.lockState == CursorLockMode.Locked)
        {
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            float dotSize = string.IsNullOrEmpty(interactionPrompt) ? 4f : 6f;
            GUI.color = string.IsNullOrEmpty(interactionPrompt) ? new Color(1f, 1f, 1f, 0.75f) : new Color(0.55f, 0.92f, 1f, 0.95f);
            GUI.DrawTexture(new Rect(cx - dotSize * 0.5f, cy - dotSize * 0.5f, dotSize, dotSize), pixelTexture);
            GUI.color = Color.white;

            if (!string.IsNullOrEmpty(interactionPrompt))
            {
                Vector2 size = promptStyle.CalcSize(new GUIContent(interactionPrompt));
                float w = size.x + 24f;
                float h = 30f;
                GUI.Label(new Rect(cx - w * 0.5f, cy + 22f, w, h), interactionPrompt, promptStyle);
            }
        }
        else
        {
            const string clickNotice = "Cliquez dans la fenêtre pour verrouiller la souris (Échap pour libérer)";
            Vector2 size = promptStyle.CalcSize(new GUIContent(clickNotice));
            float w = size.x + 24f;
            GUI.Label(new Rect((Screen.width - w) * 0.5f, Screen.height * 0.5f - 16f, w, 32f), clickNotice, promptStyle);
        }

        if (showControls)
        {
            const string controlsText = "Mode Démo PC  |  ZQSD / WASD / Flèches : Bouger   •   Shift : Courir   •   Espace : Sauter   •   Souris : Regarder   •   Clic / E : Interagir   •   Échap : Curseur   •   H : Masquer";
            Vector2 size = hintStyle.CalcSize(new GUIContent(controlsText));
            float w = Mathf.Min(size.x + 20f, Screen.width - 24f);
            GUI.Label(new Rect(12f, Screen.height - 34f, w, 24f), controlsText, hintStyle);
        }
    }

    private void EnsureGuiStyles()
    {
        if (pixelTexture == null)
        {
            pixelTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            pixelTexture.SetPixel(0, 0, Color.white);
            pixelTexture.Apply();
        }

        if (hintStyle == null)
        {
            bgTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            bgTexture.SetPixel(0, 0, new Color(0.05f, 0.07f, 0.1f, 0.55f));
            bgTexture.Apply();

            hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(10, 10, 2, 2),
                wordWrap = false
            };
            hintStyle.normal.textColor = new Color(0.92f, 0.95f, 0.98f, 0.9f);
            hintStyle.normal.background = bgTexture;

            promptStyle = new GUIStyle(hintStyle)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            promptStyle.normal.textColor = new Color(0.85f, 0.97f, 1f, 1f);
        }
    }

    private void SuspendVRForDesktop()
    {
        if (vrSuspended)
            return;
        vrSuspended = true;

        if (viewTransform != null)
        {
            poseDriver = viewTransform.GetComponent<TrackedPoseDriver>();
            if (poseDriver != null)
            {
                poseDriverWasEnabled = poseDriver.enabled;
                poseDriver.enabled = false;
            }
        }

        if (cameraOffset != null)
        {
            savedCameraOffsetY = cameraOffset.localPosition.y;
            cameraOffset.localPosition = new Vector3(0f, DesktopEyeHeight, 0f);
        }

        modalityManager = GetComponent<XRInputModalityManager>();
        if (modalityManager != null)
        {
            modalityWasEnabled = modalityManager.enabled;
            modalityManager.enabled = false;

            HideIfPresent(modalityManager.leftController);
            HideIfPresent(modalityManager.rightController);
            HideIfPresent(modalityManager.leftHand);
            HideIfPresent(modalityManager.rightHand);
        }

        Transform loco = transform.Find("Locomotion");
        if (loco != null)
        {
            locomotionRoot = loco.gameObject;
            locomotionWasActive = locomotionRoot.activeSelf;
            locomotionRoot.SetActive(false);
        }
    }

    private void HideIfPresent(GameObject obj)
    {
        if (obj == null)
            return;
        hiddenRigObjects.Add((obj, obj.activeSelf));
        obj.SetActive(false);
    }

    private void RestoreVR()
    {
        if (!vrSuspended)
            return;
        vrSuspended = false;

        if (poseDriver != null)
            poseDriver.enabled = poseDriverWasEnabled;
        if (cameraOffset != null)
            cameraOffset.localPosition = new Vector3(0f, savedCameraOffsetY, 0f);
        if (locomotionRoot != null)
            locomotionRoot.SetActive(locomotionWasActive);
        foreach ((GameObject obj, bool wasActive) in hiddenRigObjects)
        {
            if (obj != null)
                obj.SetActive(wasActive);
        }
        hiddenRigObjects.Clear();
        if (modalityManager != null)
            modalityManager.enabled = modalityWasEnabled;
    }

    private void ResetToSpawn()
    {
        controller.enabled = false;
        transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        yaw = spawnRotation.eulerAngles.y;
        pitch = 0f;
        if (viewTransform != null)
            viewTransform.localRotation = Quaternion.identity;
        verticalSpeed = 0f;
        controller.enabled = true;
    }

    private static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
