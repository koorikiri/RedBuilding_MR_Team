
using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class PCSimulator : MonoBehaviour
{
    [Header("References")]
    public RoomAlignment roomAlignment;
    public Camera playerCamera;

    [Header("Movement")]
    public float moveSpeed = 2.5f;
    public float mouseSensitivity = 0.12f;

    [Header("Interaction")]
    public float grabDistance = 3f;
    public float holdDistance = 0.65f;
    public LayerMask rayMask = ~0;

    [Header("Controller Visuals")]
    public Material rayMaterial;
    public GameObject leftControllerModel;
    public GameObject rightControllerModel;
    public float rayWidth = 0.005f;

    [Header("Independent Hand Control")]
    public float handMoveSensitivity = 0.0025f;
    public float handRotationSpeed = 120f;
    public float handDepthStep = 0.1f;

    public float minHandDepth = 0.3f;
    public float maxHandDepth = 2.5f;

    public float maxHandHorizontal = 1f;
    public float maxHandVertical = 1f;

    private Transform leftHand;
    private Transform rightHand;

    private LineRenderer leftRay;
    private LineRenderer rightRay;

    private LabGrabbable leftHeld;
    private LabGrabbable rightHeld;

    private float pitch;
    private bool running;
    public bool InputSuppressed { get; set; }
    public ControllerUIInteractor controllerUI;
    public bool showDebugOverlay = false;

    private string controlMode = "Head";

    void Awake()
    {
#if UNITY_EDITOR
        if (roomAlignment == null ||
            !roomAlignment.simulationMode ||
            playerCamera == null)
        {
            gameObject.SetActive(false);
            return;
        }

        leftHand = CreateHand("PC_LeftHand", true);
        rightHand = CreateHand("PC_RightHand", false);

        pitch = Mathf.DeltaAngle(
            0f,
            playerCamera.transform.localEulerAngles.x
        );

        ResetHands();

        running = true;
#else
        gameObject.SetActive(false);
#endif
    }

    void Start()
    {
        if (running && !InputSuppressed)
            LockCursor(true);
    }

    // 建立控制器模型及射線
    Transform CreateHand(string handName, bool isLeft)
    {
        GameObject hand = new GameObject(handName);

        hand.transform.SetParent(
            playerCamera.transform, false);

        GameObject modelPrefab = isLeft
            ? leftControllerModel
            : rightControllerModel;

        GameObject model;

        if (modelPrefab != null)
        {
            model = Instantiate(
                modelPrefab, hand.transform);

            model.transform.localRotation =
                Quaternion.identity;
        }
        else
        {
            model = GameObject.CreatePrimitive(
                PrimitiveType.Cube);

            model.transform.SetParent(
                hand.transform, false);

            model.transform.localScale =
                new Vector3(0.06f, 0.06f, 0.12f);

            if (rayMaterial != null)
            {
                model.GetComponent<Renderer>()
                    .sharedMaterial = rayMaterial;
            }
        }

        model.name = "ControllerVisual";

        model.transform.localPosition =
            new Vector3(0f, 0f, -0.15f);

        // 避免控制器模型干擾碰撞與 Raycast
        foreach (Collider col in
            model.GetComponentsInChildren<Collider>(true))
        {
            col.enabled = false;
        }

        model.SetActive(true);

        LineRenderer ray =
            hand.AddComponent<LineRenderer>();

        ray.useWorldSpace = true;
        ray.positionCount = 2;

        ray.startWidth = rayWidth;
        ray.endWidth = rayWidth;

        ray.startColor = Color.white;
        ray.endColor = Color.white;

        ray.shadowCastingMode =
            UnityEngine.Rendering.ShadowCastingMode.Off;

        ray.receiveShadows = false;

        if (rayMaterial != null)
            ray.sharedMaterial = rayMaterial;

        ray.SetPosition(0, hand.transform.position);
        ray.SetPosition(1, hand.transform.position);

        if (isLeft)
            leftRay = ray;
        else
            rightRay = ray;

        return hand.transform;
    }

    void Update()
    {
        if (!running || InputSuppressed)
            return;

        Vector2 move = Vector2.zero;
        Vector2 mouseDelta = Vector2.zero;

        bool leftDown = false;
        bool rightDown = false;

        bool leftPressed = false;
        bool rightPressed = false;

        bool leftControl = false;
        bool rightControl = false;

        bool escape = false;
        bool reset = false;

        float scroll = 0f;
        float rotateX = 0f;
        float rotateY = 0f;
        float rotateZ = 0f;

#if ENABLE_INPUT_SYSTEM

        var kb = Keyboard.current;
        var mouse = Mouse.current;

        if (kb == null || mouse == null)
            return;

        move.x = (kb.dKey.isPressed ? 1 : 0)
               - (kb.aKey.isPressed ? 1 : 0);

        move.y = (kb.wKey.isPressed ? 1 : 0)
               - (kb.sKey.isPressed ? 1 : 0);

        mouseDelta = mouse.delta.ReadValue();

        leftDown =
            mouse.leftButton.wasPressedThisFrame;

        rightDown =
            mouse.rightButton.wasPressedThisFrame;

        leftPressed = mouse.leftButton.isPressed;
        rightPressed = mouse.rightButton.isPressed;

        leftControl = kb.leftShiftKey.isPressed;
        rightControl = kb.leftCtrlKey.isPressed;

        escape = kb.escapeKey.wasPressedThisFrame;
        reset = kb.fKey.wasPressedThisFrame;

        scroll = mouse.scroll.ReadValue().y / 120f;

        rotateX = (kb.upArrowKey.isPressed ? 1 : 0)
                - (kb.downArrowKey.isPressed ? 1 : 0);

        rotateY = (kb.rightArrowKey.isPressed ? 1 : 0)
                - (kb.leftArrowKey.isPressed ? 1 : 0);

        rotateZ = (kb.eKey.isPressed ? 1 : 0)
                - (kb.qKey.isPressed ? 1 : 0);

#else

        move.x = Input.GetAxisRaw("Horizontal");
        move.y = Input.GetAxisRaw("Vertical");

        mouseDelta = new Vector2(
            Input.GetAxisRaw("Mouse X"),
            Input.GetAxisRaw("Mouse Y")
        ) * 16f;

        leftDown = Input.GetMouseButtonDown(0);
        rightDown = Input.GetMouseButtonDown(1);

        leftPressed = Input.GetMouseButton(0);
        rightPressed = Input.GetMouseButton(1);

        leftControl = Input.GetKey(KeyCode.LeftShift);
        rightControl = Input.GetKey(KeyCode.LeftControl);

        escape = Input.GetKeyDown(KeyCode.Escape);
        reset = Input.GetKeyDown(KeyCode.F);

        scroll = Input.mouseScrollDelta.y;

        rotateX = (Input.GetKey(KeyCode.UpArrow) ? 1 : 0)
                - (Input.GetKey(KeyCode.DownArrow) ? 1 : 0);

        rotateY = (Input.GetKey(KeyCode.RightArrow) ? 1 : 0)
                - (Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);

        rotateZ = (Input.GetKey(KeyCode.E) ? 1 : 0)
                - (Input.GetKey(KeyCode.Q) ? 1 : 0);

#endif

        // ESC 解除滑鼠鎖定
        if (escape)
        {
            Release(ref leftHeld, leftHand);
            Release(ref rightHeld, rightHand);

            LockCursor(false);
            return;
        }

        // 點擊 Game 視窗重新鎖定滑鼠
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            if (leftDown)
                LockCursor(true);

            return;
        }

        // 清除已被其他機制釋放的物件
        if (leftHeld != null &&
            !leftHeld.IsHeldBy(leftHand))
        {
            leftHeld = null;
        }

        if (rightHeld != null &&
            !rightHeld.IsHeldBy(rightHand))
        {
            rightHeld = null;
        }

        // 放開滑鼠按鍵後釋放物件
        if (!leftPressed)
            Release(ref leftHeld, leftHand);

        if (!rightPressed)
            Release(ref rightHeld, rightHand);

        // 重置雙手
        if (reset)
            ResetHands();

        // 左手獨立控制
        if (leftControl)
        {
            controlMode = "Left Controller";

            UpdateHand(
                leftHand,
                mouseDelta,
                scroll,
                rotateX,
                rotateY,
                rotateZ
            );
        }

        // 右手獨立控制
        else if (rightControl)
        {
            controlMode = "Right Controller";

            UpdateHand(
                rightHand,
                mouseDelta,
                scroll,
                rotateX,
                rotateY,
                rotateZ
            );
        }

        // 正常玩家移動與視角
        else
        {
            controlMode = "Head";

            UpdatePlayer(move, mouseDelta);

            // 保留原本 Q/E 旋轉功能
            float angle =
                rotateZ * handRotationSpeed
                * Time.deltaTime;

            if (leftHeld != null)
                leftHand.Rotate(0f, 0f, angle);

            if (rightHeld != null)
                rightHand.Rotate(0f, 0f, angle);
        }

        // 左右手各自進行 Raycast 抓取
        if (leftDown && (controllerUI == null || !controllerUI.TryPress(leftHand)))
            TryGrab(ref leftHeld, leftHand);

        if (rightDown && (controllerUI == null || !controllerUI.TryPress(rightHand)))
            TryGrab(ref rightHeld, rightHand);
    }

    // 玩家移動與視角
    void UpdatePlayer(Vector2 move, Vector2 mouseDelta)
    {
        transform.Rotate(
            Vector3.up,
            mouseDelta.x * mouseSensitivity,
            Space.World
        );

        pitch -= mouseDelta.y * mouseSensitivity;

        pitch = Mathf.Clamp(pitch, -85f, 85f);

        playerCamera.transform.localRotation =
            Quaternion.Euler(pitch, 0f, 0f);

        Vector3 movement =
            transform.right * move.x +
            transform.forward * move.y;

        transform.position +=
            Vector3.ClampMagnitude(movement, 1f)
            * moveSpeed * Time.deltaTime;
    }

    // 獨立手把位置與旋轉控制
    void UpdateHand(
        Transform hand,
        Vector2 mouseDelta,
        float scroll,
        float rotateX,
        float rotateY,
        float rotateZ)
    {
        if (hand == null)
            return;

        Vector3 position = hand.localPosition;

        // 上下左右移動
        position.x +=
            mouseDelta.x * handMoveSensitivity;

        position.y +=
            mouseDelta.y * handMoveSensitivity;

        // 滾輪控制前後距離
        position.z +=
            Mathf.Clamp(scroll, -3f, 3f)
            * handDepthStep;

        // 限制手把的移動範圍
        position.x = Mathf.Clamp(
            position.x,
            -maxHandHorizontal,
            maxHandHorizontal
        );

        position.y = Mathf.Clamp(
            position.y,
            -maxHandVertical,
            maxHandVertical
        );

        position.z = Mathf.Clamp(
            position.z,
            minHandDepth,
            maxHandDepth
        );

        hand.localPosition = position;

        // 獨立旋轉手把
        float speed =
            handRotationSpeed * Time.deltaTime;

        hand.Rotate(
            -rotateX * speed,
            rotateY * speed,
            rotateZ * speed,
            Space.Self
        );
    }

    // 重置左右手至初始位置
    void ResetHands()
    {
        ResetHand(leftHand, -0.25f);
        ResetHand(rightHand, 0.25f);
    }

    void ResetHand(Transform hand, float x)
    {
        if (hand == null)
            return;

        hand.localPosition =
            new Vector3(x, -0.25f, holdDistance);

        // 初始時讓兩隻手朝向前方中央
        Vector3 aimPoint = new Vector3(
            0f,
            0f,
            Mathf.Max(grabDistance, holdDistance + 0.5f)
        );

        hand.localRotation = Quaternion.LookRotation(
            aimPoint - hand.localPosition,
            Vector3.up
        );
    }

    void LateUpdate()
    {
        if (!running || InputSuppressed)
            return;

        if (controllerUI) { controllerUI.UpdateHover(leftHand); controllerUI.UpdateHover(rightHand); }
        UpdateRay(leftHand, leftRay, leftHeld);
        UpdateRay(rightHand, rightRay, rightHeld);
    }

    // 左右手獨立射線
    void UpdateRay(
        Transform hand,
        LineRenderer line,
        LabGrabbable held)
    {
        if (hand == null || line == null)
            return;

        // 持有物件時隱藏對應射線
        if (held != null && held.IsHeldBy(hand))
        {
            line.enabled = false;
            return;
        }

        line.enabled = true;

        Vector3 origin = hand.position;
        Vector3 direction = hand.forward;

        Vector3 end =
            origin + direction * grabDistance;

        if (Physics.Raycast(
            origin,
            direction,
            out RaycastHit hit,
            grabDistance,
            rayMask,
            QueryTriggerInteraction.Ignore))
        {
            end = hit.point;
        }

        if (controllerUI && controllerUI.TryGetTarget(hand, out _, out Vector3 uiPoint)) end = uiPoint;
        line.SetPosition(0, origin);
        line.SetPosition(1, end);
    }

    // 從各自手把發射 Raycast 進行抓取
    void TryGrab(
        ref LabGrabbable held,
        Transform hand)
    {
        if (hand == null)
            return;

        if (held != null && held.IsHeldBy(hand))
            return;

        held = null;

        if (Physics.Raycast(
            hand.position,
            hand.forward,
            out RaycastHit hit,
            grabDistance,
            rayMask,
            QueryTriggerInteraction.Ignore))
        {
            LabGrabbable target =
                hit.collider
                .GetComponentInParent<LabGrabbable>();

            if (target != null &&
                target.TryGrab(hand))
            {
                held = target;
            }
        }
    }

    // 釋放物件
    void Release(
        ref LabGrabbable held,
        Transform hand)
    {
        if (held != null && held.IsHeldBy(hand))
            held.Release();

        held = null;
    }

    // 滑鼠鎖定
    void LockCursor(bool locked)
    {
        Cursor.lockState = locked
            ? CursorLockMode.Locked
            : CursorLockMode.None;

        Cursor.visible = !locked;
    }

    // 畫面操作資訊
    void OnGUI()
    {
        if (!showDebugOverlay) return;
        if (!running || InputSuppressed)
            return;

        GUI.Box(
            new Rect(10, 10, 390, 150),
            ""
        );

        GUI.Label(
            new Rect(20, 15, 380, 25),
            "PC Simulator V3"
        );

        GUI.Label(
            new Rect(20, 40, 380, 25),
            "Control Mode: " + controlMode
        );

        GUI.Label(
            new Rect(20, 65, 380, 25),
            "Left Hand: " +
            (leftHeld != null
                ? leftHeld.name
                : "Empty")
        );

        GUI.Label(
            new Rect(20, 85, 380, 25),
            "Right Hand: " +
            (rightHeld != null
                ? rightHeld.name
                : "Empty")
        );

        GUI.Label(
            new Rect(20, 110, 380, 25),
            "Shift: Left | Ctrl: Right | F: Reset"
        );

        GUI.Label(
            new Rect(20, 130, 380, 25),
            "Scroll: Depth | Arrows / Q/E: Rotate"
        );
    }

    void OnApplicationFocus(bool focus)
    {
        if (!focus && running)
        {
            Release(ref leftHeld, leftHand);
            Release(ref rightHeld, rightHand);

            LockCursor(false);
        }
    }

    void OnDisable()
    {
        if (!running || InputSuppressed)
            return;

        Release(ref leftHeld, leftHand);
        Release(ref rightHeld, rightHand);

        LockCursor(false);
    }
}
