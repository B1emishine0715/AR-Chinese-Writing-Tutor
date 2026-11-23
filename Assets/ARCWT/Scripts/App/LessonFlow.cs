using ARCWT.Teaching;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ARCWT.App
{
    /// <summary>
    /// The guided learner experience on top of the existing teaching engine:
    ///
    ///   1. Choose a picture   - floating gallery of picture lessons (tree, dog, sun...)
    ///   2. Anchor the paper   - illustrated one-step-at-a-time corner guide, optional mm check
    ///   3. Learn              - picture card at the top of the sheet, coach card beside it
    ///   4. Celebrate          - stars, confetti, then next character / again / pictures
    ///
    /// Owns no teaching logic: it drives <see cref="TeachingController"/> through its public API,
    /// pauses the <see cref="StrokeRecorder"/> outside the Learn step so menu presses never leave
    /// ink, and talks to the XR calibrator only through <see cref="PaperCalibrationStatus"/>.
    ///
    /// Installed automatically next to the scene's <see cref="WritingInputRouter"/>, so the
    /// existing scene and test fixtures need no changes. Set <see cref="AutoInstall"/> false to
    /// get the previous lab-only behaviour.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LessonFlow : MonoBehaviour
    {
        public static bool AutoInstall = true;

        /// <summary>The flow currently driving a lesson, if any.</summary>
        public static LessonFlow Active { get; private set; }

        /// <summary>
        /// True while the learner is choosing a picture or anchoring the sheet - the steps where
        /// something is there to be aimed at. False while writing, so an aiming beam is never
        /// drawn out of the pen over the learner's own strokes.
        /// </summary>
        public static bool Selecting { get; private set; }

        [Header("Wiring (found automatically when empty)")]
        [SerializeField] TeachingController controller;
        [SerializeField] AudioFeedback audioFeedback;

        [Header("Layout")]
        [Tooltip("Coach card on the left of the sheet for right-handed writers, so the hand never covers it.")]
        [SerializeField] bool rightHanded = true;
        [SerializeField] float boardWidthMeters = 0.48f;
        [SerializeField] float boardDistanceMeters = 0.5f;
        [SerializeField] float boardDropMeters = 0.18f;
        [SerializeField] float pictureCardWidthMeters = 0.15f;
        [SerializeField] float coachCardWidthMeters = 0.14f;
        [SerializeField] float controlsCardWidthMeters = 0.13f;
        [SerializeField] float paperGapMeters = 0.02f;
        [Range(0f, 89f)] [SerializeField] float pictureCardTiltDegrees = 68f;
        [Range(0f, 89f)] [SerializeField] float coachCardTiltDegrees = 42f;

        [Header("Behaviour")]
        [Tooltip("Seconds on the 'Paper anchored' screen before practice starts by itself.")]
        [SerializeField] float autoStartSeconds = 12f;

        readonly GuidedSession session = new GuidedSession();
        readonly PracticeScore score = new PracticeScore();
        readonly SpatialUiSystem ui = new SpatialUiSystem();
        readonly LessonBoard board = new LessonBoard();
        readonly PictureCard picture = new PictureCard();
        readonly CoachCard coach = new CoachCard();
        readonly ControlsCard controls = new ControlsCard();

        StrokeRecorder recorder;
        PaperSurface paper;
        StrokeGuideRenderer guide;
        InkRenderer ink;
        ParticleSystem confetti;
        Material confettiMaterial;

        bool firstVisit = true;
        bool boardPlaced;
        float boardAppear, pictureAppear, coachAppear, controlsAppear;
        float boardAwaySince = -1f;
        bool showCheckResult;
        bool wasRegistrationSampling;
        bool wasPivotAccepted;
        float anchoredAt = -1f;
        float nextAnchorRequest;
        bool preferControllerTip;
        bool controllerAlreadyLoaded;

        public bool RightHanded => rightHanded;
        int shownCompleted = -1;
        string shownGlyph;
        GuidedStep lastStep = (GuidedStep)(-1);

        public GuidedSession Session => session;
        public TeachingController Controller => controller;
        public LessonBoard Board => board;
        public PictureCard Picture => picture;
        public CoachCard Coach => coach;

        /// <summary>Paper is usable: calibrated in XR, or the fixed desk paper in PC development.</summary>
        public static bool PaperReady =>
            PaperCalibrationStatus.Calibrated || PcDevelopmentMode.Current == ExecutionMode.PcDevelopment;

        // ---- installation -------------------------------------------------------------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (!AutoInstall) return;
            foreach (var router in FindObjectsByType<WritingInputRouter>(FindObjectsInactive.Exclude))
            {
                if (router.GetComponent<LessonFlow>() != null) continue;
                if (router.GetComponent<TeachingController>() == null &&
                    FindAnyObjectByType<TeachingController>() == null) continue;
                router.gameObject.AddComponent<LessonFlow>();
                Debug.Log("[ARCWT-FLOW] guided lesson flow installed");
            }
        }

        void Awake()
        {
            if (controller == null) controller = GetComponent<TeachingController>();
            if (controller == null) controller = FindAnyObjectByType<TeachingController>();
            if (audioFeedback == null) audioFeedback = GetComponent<AudioFeedback>();
            if (audioFeedback == null) audioFeedback = FindAnyObjectByType<AudioFeedback>();
        }

        void OnEnable()
        {
            Active = this;
            if (controller != null)
            {
                recorder = controller.Recorder;
                paper = controller.Placement != null ? controller.Placement.Paper : null;
                if (paper != null)
                {
                    guide = paper.GetComponentInChildren<StrokeGuideRenderer>(true);
                    ink = paper.GetComponentInChildren<InkRenderer>(true);
                }
                controller.AttemptEvaluated += OnAttempt;
                controller.CharacterCompleted += OnCharacterCompleted;
            }
            if (guide == null) guide = FindAnyObjectByType<StrokeGuideRenderer>();
            if (ink == null) ink = FindAnyObjectByType<InkRenderer>();

            session.Changed += OnSessionChanged;
            board.LessonChosen += OnLessonChosen;
            board.AnchorAction += OnAnchorAction;
            picture.Action += OnPictureAction;
            coach.Action += OnCoachAction;
            PaperCalibrationStatus.CalibrationSucceeded += OnCalibrated;
            LessonNavigation.HomeRequested += OpenGallery;
            UiPointer.Clicked += OnUiClicked;
            UiPointer.HoverEntered += OnUiHover;

            lastStep = (GuidedStep)(-1);
            ApplyStep();
        }

        void OnDisable()
        {
            if (Active == this) { Active = null; Selecting = false; }
            if (controller != null)
            {
                controller.AttemptEvaluated -= OnAttempt;
                controller.CharacterCompleted -= OnCharacterCompleted;
                controller.Playlist = null;
            }
            session.Changed -= OnSessionChanged;
            board.LessonChosen -= OnLessonChosen;
            board.AnchorAction -= OnAnchorAction;
            picture.Action -= OnPictureAction;
            coach.Action -= OnCoachAction;
            PaperCalibrationStatus.CalibrationSucceeded -= OnCalibrated;
            LessonNavigation.HomeRequested -= OpenGallery;
            UiPointer.Clicked -= OnUiClicked;
            UiPointer.HoverEntered -= OnUiHover;

            if (recorder != null) recorder.Paused = false;
            SetGuidesVisible(true);
            board.Destroy();
            picture.Destroy();
            coach.Destroy();
            controls.Destroy();
            if (confetti != null) Ui.Destroy(confetti.gameObject);
            if (confettiMaterial != null) Ui.Destroy(confettiMaterial);
            confetti = null;
        }

        // ---- per frame ----------------------------------------------------------------------

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            var head = HeadCamera();
            ui.Tick(head, PcDevelopmentMode.Current == ExecutionMode.PcDevelopment);
            HandleKeyboard();

            // The calibrator can start on its own (A button, pen rear long-press, device change),
            // and the paper can become invalid (pen connected/disconnected): show the guide.
            bool pc = PcDevelopmentMode.Current == ExecutionMode.PcDevelopment;
            if (!pc && session.Step != GuidedStep.AnchorPaper &&
                (PaperCalibrationStatus.Capturing || (session.Step == GuidedStep.Learn && !PaperReady)))
                session.RecalibrationStarted();

            // A device change cancels capture; keep the guide alive instead of stalling on it.
            if (session.Step == GuidedStep.AnchorPaper && !PaperReady && !PaperCalibrationStatus.Capturing &&
                !(PaperCalibrationStatus.Pivot.HasResult && !PaperCalibrationStatus.Pivot.Accepted) &&
                !PaperCalibrationStatus.Pivot.Active && Time.unscaledTime >= nextAnchorRequest)
            {
                nextAnchorRequest = Time.unscaledTime + 1f;
                BeginAnchoring();
            }

            TrackAnchorSubstate();
            SyncWithController();

            switch (session.Step)
            {
                case GuidedStep.ChooseLesson: break;
                case GuidedStep.AnchorPaper: board.ShowAnchor(BuildAnchorView(), true); break;
                case GuidedStep.Learn: RefreshLearn(); break;
                case GuidedStep.Celebrate: coach.Show(controller, ControllerStatus.PenActive, HintLine(), null); break;
            }

            if (session.Step == GuidedStep.AnchorPaper && anchoredAt > 0f && !showCheckResult &&
                !PaperCalibrationStatus.Capturing && autoStartSeconds > 0f &&
                Time.unscaledTime - anchoredAt > autoStartSeconds)
                StartLearning();

            board.Tick(dt);
            picture.Tick(dt);
            coach.Tick(dt);
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            bool boardShown = session.Step == GuidedStep.ChooseLesson || session.Step == GuidedStep.AnchorPaper;
            bool cardsShown = session.Step == GuidedStep.Learn || session.Step == GuidedStep.Celebrate;

            boardAppear = Animate(board.Root, boardAppear, boardShown, dt, boardWidthMeters / LessonBoard.WidthUnits);
            pictureAppear = Animate(picture.Root, pictureAppear, cardsShown, dt, pictureCardWidthMeters / PictureCard.WidthUnits);
            coachAppear = Animate(coach.Root, coachAppear, cardsShown, dt, coachCardWidthMeters / CoachCard.WidthUnits);

            Selecting = boardShown;
            if (boardShown) FollowBoard();
            if (cardsShown) PlaceCards();

            // The button legend is only useful while it is in front of the learner, so it is
            // never hidden - it moves between the board and the sheet with the rest of the flow.
            controls.Show(ControllerStatus.PenActive);
            controlsAppear = Animate(controls.Root, controlsAppear, true, dt,
                controlsCardWidthMeters / ControlsCard.WidthUnits);
            PlaceControls(boardShown);
        }

        static float Animate(RectTransform root, float amount, bool shown, float dt, float metersPerUnit)
        {
            if (root == null) return 0f;
            amount = Mathf.MoveTowards(amount, shown ? 1f : 0f, dt / 0.3f);
            float s = shown ? Ease.OutBack(amount) : Ease.OutCubic(amount);
            root.localScale = Vector3.one * metersPerUnit * Mathf.Max(0.0001f, s);
            bool visible = shown || amount > 0.001f;
            if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
            return amount;
        }

        // ---- steps --------------------------------------------------------------------------

        void OnSessionChanged(GuidedSession _) => ApplyStep();

        void ApplyStep()
        {
            var step = session.Step;
            bool entering = step != lastStep;
            lastStep = step;

            if (recorder != null) recorder.Paused = step != GuidedStep.Learn;
            SetGuidesVisible(step == GuidedStep.Learn || step == GuidedStep.Celebrate);

            switch (step)
            {
                case GuidedStep.ChooseLesson:
                    board.ShowGallery(session, firstVisit);
                    if (entering) PlaceBoard(anchorMode: false);
                    break;

                case GuidedStep.AnchorPaper:
                    if (entering)
                    {
                        showCheckResult = false;
                        anchoredAt = PaperCalibrationStatus.Calibrated && !PaperCalibrationStatus.Capturing ? Time.unscaledTime : -1f;
                        if (!PaperCalibrationStatus.Capturing && !PaperCalibrationStatus.Calibrated) BeginAnchoring();
                        PlaceBoard(anchorMode: true);
                    }
                    board.ShowAnchor(BuildAnchorView(), true);
                    break;

                case GuidedStep.Learn:
                    EnterLearn();
                    break;

                case GuidedStep.Celebrate:
                    picture.ShowCelebration(session, controller != null ? controller.Character : null);
                    coach.ClearVerdict();
                    Burst();
                    break;
            }
            Debug.Log($"[ARCWT-FLOW] step {step}" + (session.Lesson != null ? $" lesson={session.Lesson.Id} char={session.Character?.Glyph}" : ""));
        }

        void EnterLearn()
        {
            if (controller == null || session.Character == null) return;
            controller.Playlist = session.Lesson.Glyphs;
            string glyph = session.Character.Glyph;
            // Always restart at Watch: the learner has just looked at the paper.
            if (controllerAlreadyLoaded && controller.Glyph == glyph && !controller.IsComplete) { }
            else if (controller.Glyph != glyph || controller.IsComplete || shownGlyph != glyph) controller.LoadCharacter(glyph);
            else controller.ReplayGuidance();
            controllerAlreadyLoaded = false;
            score.Reset(glyph);
            shownGlyph = glyph;
            shownCompleted = -1;
            coach.ClearVerdict();
            firstVisit = false;
            RefreshLearn();
        }

        void RefreshLearn()
        {
            if (controller == null || controller.Character == null) return;
            int completed = controller.CompletedStrokeCount;
            if (completed != shownCompleted || shownGlyph != controller.Glyph || picture.Root == null ||
                !picture.Root.Find("Lesson").gameObject.activeSelf)
            {
                shownCompleted = completed;
                shownGlyph = controller.Glyph;
                picture.ShowLesson(session, controller.Character, completed);
            }
            coach.Show(controller, ControllerStatus.PenActive, HintLine(), CheckPrompt());
        }

        void SyncWithController()
        {
            if (controller == null || session.Lesson == null) return;

            // X/Y, pen front-hold or the 1-5 keys changed the character.
            if (session.Character != null && controller.Glyph != session.Character.Glyph &&
                (session.Step == GuidedStep.Learn || session.Step == GuidedStep.Celebrate))
            {
                // The controller already loaded this character; the session only follows.
                controllerAlreadyLoaded = true;
                if (!session.SelectCharacter(controller.Glyph))
                {
                    var lesson = LessonCatalog.FindByGlyph(controller.Glyph);
                    if (lesson != null) session.ChooseLesson(lesson, PaperReady, lesson.IndexOf(controller.Glyph));
                }
                return;
            }

            // B / stick click restarted a finished character.
            if (session.Step == GuidedStep.Celebrate && !controller.IsComplete) session.PracticeAgain();
        }

        // ---- choosing -----------------------------------------------------------------------

        void OnLessonChosen(LessonDefinition lesson)
        {
            if (audioFeedback != null) audioFeedback.PlayUi("select");
            Debug.Log($"[ARCWT-FLOW] lesson chosen: {lesson.Id}");
            session.ChooseLesson(lesson, PaperReady);
        }

        public void OpenGallery()
        {
            if (session.Step == GuidedStep.ChooseLesson) return;
            // Leaving mid-anchoring: stop capturing so the trigger selects cards again.
            if (PaperCalibrationStatus.Capturing) PaperCalibrationStatus.RequestCancelCapture();
            showCheckResult = false;
            anchoredAt = -1f;
            session.OpenGallery();
        }

        // ---- anchoring ----------------------------------------------------------------------

        void BeginAnchoring()
        {
            if (PcDevelopmentMode.Current == ExecutionMode.PcDevelopment)
            {
                session.PaperAnchored();
                return;
            }
            // Pen calibration starts itself; controllers start here with their current method.
            if (preferControllerTip && !ControllerStatus.PenActive && !PaperCalibrationStatus.ControllerTipKnown)
                PaperCalibrationStatus.RequestPivotCalibration();
            else PaperCalibrationStatus.RequestCalibration();
        }

        void TrackAnchorSubstate()
        {
            var reg = PaperCalibrationStatus.Registration;
            if (wasRegistrationSampling && !reg.Sampling && (reg.BaselineDone || reg.FollowUpDone))
            {
                showCheckResult = true;
                anchoredAt = -1f;
            }
            wasRegistrationSampling = reg.Sampling;

            var pivot = PaperCalibrationStatus.Pivot;
            bool accepted = pivot.HasResult && pivot.Accepted && !pivot.Active;
            if (accepted && !wasPivotAccepted && session.Step == GuidedStep.AnchorPaper)
            {
                PaperCalibrationStatus.RequestCaptureMethod(CaptureMethod.ControllerTip);
                PaperCalibrationStatus.RequestCalibration();
            }
            wasPivotAccepted = accepted;
        }

        AnchorView BuildAnchorView()
        {
            var view = new AnchorView
            {
                Method = PaperCalibrationStatus.Method,
                ControllerTipKnown = PaperCalibrationStatus.ControllerTipKnown,
                CornerIndex = PaperCalibrationStatus.CapturedCount,
                Error = PaperCalibrationStatus.Error,
                PaperSizeMeters = PaperCalibrationStatus.SizeMeters,
                Pivot = PaperCalibrationStatus.Pivot,
                Registration = PaperCalibrationStatus.Registration
            };
            bool cornerCapture = PaperCalibrationStatus.State != null && PaperCalibrationStatus.State.StartsWith("Capture");
            if (view.Pivot.Active || (view.Pivot.HasResult && !view.Pivot.Accepted && !cornerCapture)) view.Mode = AnchorView.Stage.FindTip;
            else if (view.Registration.Sampling) view.Mode = AnchorView.Stage.Checking;
            else if (cornerCapture || !PaperCalibrationStatus.Calibrated) view.Mode = AnchorView.Stage.Corners;
            else if (showCheckResult) view.Mode = AnchorView.Stage.CheckDone;
            else view.Mode = AnchorView.Stage.Anchored;
            return view;
        }

        void OnCalibrated(Vector2 size)
        {
            anchoredAt = Time.unscaledTime;
            showCheckResult = false;
            if (session.Step != GuidedStep.AnchorPaper) return;
            board.ShowAnchor(BuildAnchorView(), true);
        }

        void OnAnchorAction(string action)
        {
            var view = BuildAnchorView();
            switch (action)
            {
                case "primary":
                    StartLearning();
                    break;
                case "secondary":
                    if (view.Mode == AnchorView.Stage.Anchored) PaperCalibrationStatus.RequestRegistrationCheck();
                    else if (view.Mode == AnchorView.Stage.Checking) PaperCalibrationStatus.RequestRegistrationCheck(); // toggles off
                    else if (view.Mode == AnchorView.Stage.CheckDone) { showCheckResult = false; PaperCalibrationStatus.RequestCalibration(); }
                    anchoredAt = -1f;
                    break;
                case "method-tip":
                    preferControllerTip = true;
                    PaperCalibrationStatus.RequestCaptureMethod(CaptureMethod.ControllerTip);
                    if (!PaperCalibrationStatus.ControllerTipKnown) PaperCalibrationStatus.RequestPivotCalibration();
                    else PaperCalibrationStatus.RequestCalibration();
                    break;
                case "method-ray":
                    preferControllerTip = false;
                    PaperCalibrationStatus.RequestCaptureMethod(CaptureMethod.ControllerRay);
                    PaperCalibrationStatus.RequestCalibration();
                    break;
                case "find-tip":
                    PaperCalibrationStatus.RequestPivotCalibration();
                    break;
                case "back":
                    OpenGallery();
                    break;
            }
        }

        void StartLearning()
        {
            anchoredAt = -1f;
            showCheckResult = false;
            if (!PaperReady) return;
            if (session.Lesson == null) session.OpenGallery();
            else session.PaperAnchored();
        }

        // ---- learning -----------------------------------------------------------------------

        void OnAttempt(AttemptRecord record)
        {
            if (session.Step != GuidedStep.Learn) return;
            score.Record(record);
            int attempts = controller != null ? controller.AttemptsThisPhase : 1;
            // The record carries the phase the attempt was made in; AttemptsThisPhase is read
            // before the transition (the event is raised first), so a miss counts correctly.
            coach.ShowVerdict(CoachScript.Verdict(record.Result, record.Phase, record.StrokeIndex, attempts));
        }

        void OnCharacterCompleted(CharacterDefinition character)
        {
            if (session.Step != GuidedStep.Learn) return;
            int stars = score.StarsFor(character.StrokeCount);
            Debug.Log($"[ARCWT-FLOW] {character.Glyph} complete: {stars} stars, {score.Misses} misses");
            session.CharacterCompleted(stars);
        }

        void OnPictureAction(string action)
        {
            switch (action)
            {
                case "next":
                    if (!session.AdvanceCharacter()) session.OpenGallery();
                    break;
                case "again":
                    session.PracticeAgain();
                    break;
                case "lessons":
                    session.OpenGallery();
                    break;
            }
        }

        void OnCoachAction(string action)
        {
            switch (action)
            {
                case "replay": if (controller != null) controller.ReplayGuidance(); break;
                case "lessons": OpenGallery(); break;
                case "check":
                    session.RecalibrationStarted();
                    PaperCalibrationStatus.RequestRegistrationCheck();
                    break;
            }
        }

        string HintLine()
        {
            if (PcDevelopmentMode.Current == ExecutionMode.PcDevelopment) return "Mouse to write - R retry - G replay - Esc pictures";
            return ControllerStatus.PenActive
                ? "Rear tap: retry - Front tap: replay - Hold front: next"
                : "B retry - Stick replay - X/Y switch - Menu: pictures";
        }

        static string CheckPrompt()
        {
            var r = PaperCalibrationStatus.Registration;
            if (!r.BaselineDone || r.FollowUpDone || r.Sampling) return null;
            return r.FollowUpReady ? "5-min accuracy check" : null;
        }

        // ---- keyboard (PC development) ------------------------------------------------------

        void HandleKeyboard()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.escapeKey.wasPressedThisFrame) OpenGallery();
            if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)
            {
                if (session.Step == GuidedStep.ChooseLesson) OnLessonChosen(LessonCatalog.All[0]);
                else if (session.Step == GuidedStep.AnchorPaper) StartLearning();
                else if (session.Step == GuidedStep.Celebrate) OnPictureAction("next");
            }
        }

        // ---- placement ----------------------------------------------------------------------

        Camera HeadCamera()
        {
            var main = Camera.main;
            if (main != null && main.isActiveAndEnabled) return main;
            foreach (var c in Camera.allCameras)
                if (c.isActiveAndEnabled) return c;
            return null;
        }

        /// <summary>World-lock the board in front of the learner, slightly below eye level.</summary>
        void PlaceBoard(bool anchorMode)
        {
            board.Build();
            var head = HeadCamera();
            if (head == null || board.Root == null) return;
            var t = head.transform;
            var flat = Vector3.ProjectOnPlane(t.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(t.up, Vector3.up);
            flat.Normalize();

            bool pc = PcDevelopmentMode.Current == ExecutionMode.PcDevelopment;
            float distance = pc ? 0.75f : boardDistanceMeters;
            // While anchoring the learner looks down at the desk, so lift the board out of the way.
            float drop = pc ? 0f : anchorMode ? boardDropMeters * 0.35f : boardDropMeters;
            var pos = t.position + flat * distance + Vector3.down * drop;
            var toHead = t.position - pos;
            board.Root.SetPositionAndRotation(pos, Quaternion.LookRotation(-toHead.normalized, Vector3.up));
            boardPlaced = true;
            boardAwaySince = -1f;
        }

        /// <summary>World-locked, but if the learner turns away for a while it comes back into view.</summary>
        void FollowBoard()
        {
            if (!boardPlaced || board.Root == null) { PlaceBoard(session.Step == GuidedStep.AnchorPaper); return; }
            var head = HeadCamera();
            if (head == null) return;
            var to = board.Root.position - head.transform.position;
            float angle = Vector3.Angle(head.transform.forward, to);
            if (angle < 55f) { boardAwaySince = -1f; return; }
            if (boardAwaySince < 0f) boardAwaySince = Time.unscaledTime;
            if (Time.unscaledTime - boardAwaySince > 1.8f) PlaceBoard(session.Step == GuidedStep.AnchorPaper);
        }

        /// <summary>
        /// Picture card stands behind the top edge, leaning back; the coach card sits beside the
        /// sheet on the non-writing side, tilted up toward the learner like a lectern.
        /// </summary>
        void PlaceCards()
        {
            if (paper == null) return;
            var pt = paper.transform;
            Vector3 n = pt.TransformDirection(new Vector3(0f, 0f, paper.VisibleFaceLocalZ)).normalized; // toward reader
            Vector3 u = pt.up.normalized;                                                                // toward far edge
            Vector3 r = Vector3.Cross(n, u).normalized;                                                  // reader's right
            float w = paper.WidthMeters, h = paper.HeightMeters;
            Vector3 c = pt.position;

            if (picture.Root != null)
            {
                Lectern(pictureCardTiltDegrees, n, u, out var rot, out var cardUp);
                float height = PictureCard.HeightUnits * pictureCardWidthMeters / PictureCard.WidthUnits;
                var bottom = c + u * (h * 0.5f + paperGapMeters) + n * 0.002f;
                picture.Root.SetPositionAndRotation(bottom + cardUp * (height * 0.5f), rot);
            }

            if (coach.Root != null)
            {
                Lectern(coachCardTiltDegrees, n, u, out var rot, out var cardUp);
                float width = coachCardWidthMeters;
                float height = CoachCard.HeightUnits * width / CoachCard.WidthUnits;
                float side = rightHanded ? -1f : 1f;
                var bottom = c + r * side * (w * 0.5f + paperGapMeters + width * 0.5f) - u * (h * 0.2f) + n * 0.002f;
                coach.Root.SetPositionAndRotation(bottom + cardUp * (height * 0.5f), rot);
            }
        }

        /// <summary>Beside the board while choosing or anchoring, beside the sheet while writing.</summary>
        void PlaceControls(bool besideBoard)
        {
            if (controls.Root == null) return;
            float width = controlsCardWidthMeters;
            float height = ControlsCard.HeightUnits * width / ControlsCard.WidthUnits;

            if (besideBoard)
            {
                if (!boardPlaced || board.Root == null) return;
                float half = boardWidthMeters * 0.5f + width * 0.5f + 0.04f;
                controls.Root.SetPositionAndRotation(
                    board.Root.position - board.Root.right * half, board.Root.rotation);
                return;
            }

            if (paper == null) return;
            var pt = paper.transform;
            Vector3 n = pt.TransformDirection(new Vector3(0f, 0f, paper.VisibleFaceLocalZ)).normalized;
            Vector3 u = pt.up.normalized;
            Vector3 r = Vector3.Cross(n, u).normalized;
            Lectern(coachCardTiltDegrees, n, u, out var rot, out var cardUp);
            // The far side from the coach card, so the two never cover each other.
            float side = rightHanded ? 1f : -1f;
            var bottom = pt.position
                         + r * side * (paper.WidthMeters * 0.5f + paperGapMeters + width * 0.5f)
                         - u * (paper.HeightMeters * 0.2f) + n * 0.002f;
            controls.Root.SetPositionAndRotation(bottom + cardUp * (height * 0.5f), rot);
        }

        /// <summary>
        /// Orientation of a card lying on the paper plane and lifted by <paramref name="tilt"/>
        /// degrees around its bottom edge, readable from the learner's side.
        /// </summary>
        static void Lectern(float tilt, Vector3 n, Vector3 u, out Quaternion rotation, out Vector3 cardUp)
        {
            float a = tilt * Mathf.Deg2Rad;
            cardUp = (u * Mathf.Cos(a) + n * Mathf.Sin(a)).normalized;
            var facing = (n * Mathf.Cos(a) - u * Mathf.Sin(a)).normalized;
            rotation = Quaternion.LookRotation(-facing, cardUp);
        }

        void SetGuidesVisible(bool visible)
        {
            if (guide != null && guide.enabled != visible) guide.enabled = visible;
            if (ink != null && ink.enabled != visible) ink.enabled = visible;
        }

        // ---- delight ------------------------------------------------------------------------

        void OnUiClicked(SpatialButton _) { if (audioFeedback != null) audioFeedback.PlayUi("click"); }
        void OnUiHover(SpatialButton _) { if (audioFeedback != null) audioFeedback.PlayUi("hover"); }

        /// <summary>Confetti over the paper when a character is finished.</summary>
        void Burst()
        {
            if (paper == null) return;
            if (confetti == null)
            {
                var go = new GameObject("Confetti (generated)") { hideFlags = HideFlags.DontSave };
                confetti = go.AddComponent<ParticleSystem>();
                confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = confetti.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.2f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 1.9f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.004f, 0.008f);
                main.gravityModifier = 0.35f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = new ParticleSystem.MinMaxGradient(UiPalette.Gold, UiPalette.Vermilion)
                    { mode = ParticleSystemGradientMode.RandomColor };
                main.maxParticles = 200;
                var emission = confetti.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 90) });
                var shape = confetti.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 30f;
                shape.radius = 0.03f;
                var rotation = confetti.rotationOverLifetime;
                rotation.enabled = true;
                rotation.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
                var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
                confettiMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
                var renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = confettiMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            var n = paper.transform.TransformDirection(new Vector3(0f, 0f, paper.VisibleFaceLocalZ)).normalized;
            confetti.transform.SetPositionAndRotation(paper.transform.position + n * 0.02f, Quaternion.LookRotation(n));
            confetti.Play(true);
        }
    }
}
