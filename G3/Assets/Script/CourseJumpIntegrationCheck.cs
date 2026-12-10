#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

internal sealed class CourseJumpIntegrationCheck : MonoBehaviour
{
    private static readonly BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly List<string> observations = new();
    private int warmup;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Attach()
    {
        if (!Environment.GetCommandLineArgs().Contains("-courseJumpIntegrationCheck")) return;
        Physics2D.simulationMode = SimulationMode2D.Script;
        new GameObject("Course jump integration check").AddComponent<CourseJumpIntegrationCheck>();
    }

    private void Update()
    {
        if (++warmup < 3) return;
        enabled = false;
        try
        {
            var player = FindFirstObjectByType<PlayerMove_2D>();
            player.enabled = false;
            var body = Get<Rigidbody2D>(player, "MachineRb");
            var detector = player.GetComponent<WhiteCourseDetector2D>();
            string scene = gameObject.scene.name;
            if (scene == "Racing_2D_corse")
            {
                Require(Get<bool>(player, "courseRelativeJump"), "The actual scene must enable the jump.");
                VerifyExistingCurves();
                VerifyBranches();
                VerifyActualCurve(player, body, detector);
                VerifyPlayerJump(player, body, detector);
                VerifyCheckpoint(player, body, detector);
            }
            else
            {
                Require(!Get<bool>(player, "courseRelativeJump"), "Other stages keep their existing controls.");
                VerifyCheckpoint(player, body, detector);
                var goal = GameObject.FindGameObjectWithTag("Goal").GetComponent<Collider2D>();
                Place(body, goal.bounds.center);
                Require(Get<bool>(player, "isGoal"), "Original goal must fire using the actual Player collider.");
                Note($"{scene}: original goal triggered");
            }
            foreach (var line in observations) Debug.Log("COURSE_JUMP_CHECK " + line);
            File.WriteAllLines(Path.GetFullPath($"../course-jump-{scene}.txt"), observations);
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            foreach (var line in observations) Debug.Log("COURSE_JUMP_CHECK " + line);
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }

    private static void VerifyExistingCurves()
    {
        int tries = 0, landedCount = 0, intentionalExits = 0;
        foreach (var curve in FindObjectsByType<StageCurve>(FindObjectsSortMode.None))
        {
            var source = curve.GetComponent<PolygonCollider2D>();
            var points = StageCurve.SampleCenterline(curve.ControlPoints, curve.SegmentsPerSpan, curve.SmoothCurve, curve.ClosedLoop);
            var world = points.Select(p => (Vector2)curve.transform.TransformPoint(p)).ToArray();
            float length = Enumerable.Range(1, world.Length - 1).Sum(i => Vector2.Distance(world[i - 1], world[i]));
            for (int i = 1; i <= 2; i++)
            {
                int index = Mathf.Clamp(world.Length * i / 4, 0, world.Length - 2);
                var forward = (world[index + 1] - world[index]).normalized;
                var normal = new Vector2(-forward.y, forward.x);
                Vector2 start = world[index] + normal * (curve.Thickness * .5f + .6f);
                var jump = new CourseJump2D();
                Require(jump.Begin(source, start, normal, forward, 12f), "Cannot begin on authored curve.");
                tries++;
                int steps = 0;
                while (jump.Active && steps++ < 75)
                {
                    bool tracked = jump.Advance(20f, 30f, 1f / 60f, out _, out _, out _, out _, out var landing);
                    if (!tracked) intentionalExits++;
                    if (landing != null) landedCount++;
                }
                Require(!jump.Active && steps <= 49, $"Jump did not settle in {steps} steps on {curve.transform.position}.");
            }
            Note($"Authored curve at {curve.transform.position}, path length {length:F1}: exercised two takeoff points");
        }
        Require(tries >= 8 && landedCount >= 4 && tries == landedCount + intentionalExits, "Incomplete scene curve coverage.");
        Note($"Existing curves: {tries} starts, {landedCount} mapped landings, {intentionalExits} handoffs at a route end");
    }

    private static void VerifyBranches()
    {
        Vector2 origin = new(1500f, 1500f);
        var first = Floor(origin, 0f, 8f);
        var straight = Floor(origin + Vector2.right * 8f, 0f, 24f);
        var fork = Floor(origin + Vector2.right * 8f, 30f, 24f);
        Physics2D.SyncTransforms();
        Require(JumpAcross(first, origin) == straight, "A matching direction should select the straight branch.");
        straight.enabled = false;
        Physics2D.SyncTransforms();
        Require(JumpAcross(first, origin) == fork, "A connected alternate branch should support landing.");
        fork.enabled = false;
        Floor(origin + Vector2.right * 10f, 0f, 24f);
        Physics2D.SyncTransforms();
        Require(JumpAcross(first, origin) == null, "A two-unit gap must release to normal physics.");
        Note("Branch fixture: straight selected, alternate selected when available, gap not snapped");
    }

    private static Collider2D JumpAcross(Collider2D first, Vector2 origin)
    {
        var jump = new CourseJump2D();
        Require(jump.Begin(first, origin + new Vector2(4f, .6f), Vector2.up, Vector2.right, 12f), "Fixture takeoff.");
        Collider2D landed = null;
        for (int step = 0; step < 60 && jump.Active; step++)
            jump.Advance(20f, 30f, 1f / 60f, out _, out _, out _, out _, out landed);
        return landed;
    }

    private static BoxCollider2D Floor(Vector2 start, float angle, float length)
    {
        var obj = new GameObject("Integration fixture road");
        obj.layer = LayerMask.NameToLayer("WhiteCourse");
        obj.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 0f, angle));
        var box = obj.AddComponent<BoxCollider2D>();
        box.offset = new Vector2(length * .5f, -.5f);
        box.size = new Vector2(length, 1f);
        return box;
    }

    private static void VerifyPlayerJump(PlayerMove_2D player, Rigidbody2D body, WhiteCourseDetector2D detector)
    {
        Vector2 origin = new(1700f, 1700f);
        var floor = Floor(origin, 0f, 100f);
        var ceiling = Floor(origin + new Vector2(100f, 10f), 180f, 100f);
        var barrier = new GameObject("Integration test wall").AddComponent<BoxCollider2D>();
        barrier.tag = "Wall";
        barrier.size = new Vector2(1f, 1.1f);
        barrier.transform.position = origin + new Vector2(18f, .55f);
        Place(body, origin + new Vector2(10f, .68f));
        detector.ResumeFollowing(floor, Vector2.up, Vector2.right);
        Set(player, "Speed", 20f);
        Set(player, "inputAccel", true);
        Set(player, "jumpRequested", true);
        Tick(player);
        Require(Get<CourseJump2D>(player, "courseJump").Active, "Player must use the connected jump in FixedUpdate.");
        float peak = body.position.y;
        int ticks;
        for (ticks = 1; ticks < 65 && !detector.IsGrounded; ticks++)
        {
            Tick(player);
            peak = Mathf.Max(peak, body.position.y);
        }
        Require(detector.IsGrounded && detector.GroundCollider == floor && peak - origin.y > 2f &&
            body.position.x > barrier.bounds.max.x && Get<int>(player, "hp") == Get<int>(player, "hpmax"),
            "Player did not clear the wall and land after the mapped jump.");
        Note($"Live Player Rigidbody2D: jump landed after {ticks} physics steps, peak above road {peak - origin.y:F2}");

        Place(body, origin + new Vector2(10f, .68f));
        detector.ResumeFollowing(floor, Vector2.up, Vector2.right);
        for (int i = 0; i < 45 && Get<int>(player, "hp") == Get<int>(player, "hpmax"); i++)
            Tick(player);
        Require(Get<int>(player, "hp") == Get<int>(player, "hpmax") - Get<int>(player, "damage"),
            "The same wall must deal damage when approached without jumping.");
        Note("Live Player: same obstacle cleared at HP 100 when jumping; direct collision reduced HP to 60");

        Place(body, origin + new Vector2(45f, .68f));
        detector.ResumeFollowing(floor, Vector2.up, Vector2.right);
        Set(player, "Speed", 20f);
        Set(player, "jumpRequested", true);
        Tick(player);
        Call(player, "GRAVITY");
        Require(!Get<CourseJump2D>(player, "courseJump").Active && player.G_On == -1, "Gravity reversal must hand off the airborne jump.");
        Tick(player);
        Require(body.linearVelocity.y > 0f && Get<bool>(player, "freeJumpMomentum"), "Gravity reversal must retain airborne momentum.");
        for (int i = 0; i < 90 && !detector.IsGrounded; i++)
            Tick(player);
        Require(detector.IsGrounded && detector.GroundCollider == ceiling,
            "Gravity reversal during the jump must land on the ceiling.");
        Note("Live Player: gravity reversal preserved free-air momentum during the jump and landed on the ceiling");
        Call(player, "Reset");
    }

    private static void VerifyActualCurve(PlayerMove_2D player, Rigidbody2D body, WhiteCourseDetector2D detector)
    {
        var curve = FindObjectsByType<StageCurve>(FindObjectsSortMode.None)
            .Single(c => Vector2.Distance(c.transform.position, new Vector2(121.67f, -35.53f)) < .07f);
        var road = curve.GetComponent<PolygonCollider2D>();
        var center = StageCurve.SampleCenterline(curve.ControlPoints, curve.SegmentsPerSpan, curve.SmoothCurve, curve.ClosedLoop);
        StageCurve.BuildRibbonEdges(center, curve.Thickness, curve.ClosedLoop, out var edge, out _);
        int landed = 0;
        foreach (int part in new[] { 2, 3, 4, 5 })
        {
            Call(player, "Reset");
            int i = edge.Count * part / 10;
            Vector2 point = curve.transform.TransformPoint(edge[i]);
            Vector2 next = curve.transform.TransformPoint(edge[i + 1]);
            var tangent = (next - point).normalized;
            var normal = new Vector2(-tangent.y, tangent.x);
            Place(body, point + normal * .7f);
            body.rotation = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
            Physics2D.SyncTransforms();
            detector.ResumeFollowing(road, normal, tangent);
            Set(player, "Speed", 20f);
            Set(player, "inputAccel", true);
            Set(player, "jumpRequested", true);
            Tick(player);
            Require(Get<CourseJump2D>(player, "courseJump").Active, "Live player did not launch on the actual curve.");
            for (int n = 1; n < 65 && !detector.IsGrounded && Get<int>(player, "hp") > 0; n++)
                Tick(player);
            if (detector.IsGrounded && detector.GroundCollider == road && Get<int>(player, "hp") > 0)
                landed++;
            Note($"Live authored curve, start {part}/10: grounded={detector.IsGrounded}, same road={detector.GroundCollider == road}, HP={Get<int>(player, "hp")}, position={body.position}");
        }
        Require(landed == 4, $"Authored road live jump: {landed}/4 landings.");
        Call(player, "Reset");
    }

    private static void VerifyCheckpoint(PlayerMove_2D player, Rigidbody2D body, WhiteCourseDetector2D detector)
    {
        var checkpoint = GameObject.FindGameObjectWithTag("CheckPoint").GetComponent<Collider2D>();
        Call(player, "GRAVITY");
        Set(player, "GRAVITY_CTR", true);
        detector.ResetForwardDirection(Vector2.left);
        Place(body, checkpoint.bounds.center);
        Call(player, "CaptureCheckpoint");
        Vector2 saved = Get<Vector2>(player, "RespawnPos");
        Require((saved - body.position).sqrMagnitude < .01f, "Actual checkpoint trigger must save the current position.");
        int sign = player.G_On;
        bool gateAccess = Get<bool>(player, "GRAVITY_CTR");
        Require(sign == -1 && Get<int>(player, "respawnGravitySign") == -1, "Checkpoint must save inverted gravity.");
        Vector2 target = body.position;
        Place(body, target + new Vector2(0f, 60f));
        Call(player, "GRAVITY");
        Set(player, "Speed", 18f);
        Set(player, "hp", 0);
        Set(player, "RespawnCount", Get<int>(player, "RespawnCT") - 1);
        Call(player, "Update");
        Require((body.position - saved).sqrMagnitude < .01f && player.G_On == -1 &&
            Get<bool>(player, "GRAVITY_CTR") == gateAccess && Get<int>(player, "hp") == Get<int>(player, "hpmax") &&
            Mathf.Abs(Get<float>(player, "Speed")) < .001f &&
            Vector2.Dot(detector.GetTangent(player.G_On), Vector2.left) > .9f &&
            !Get<CourseJump2D>(player, "courseJump").Active,
            "Respawn did not restore checkpoint, gravity, direction and reset run state.");
        Physics2D.Simulate(Time.fixedDeltaTime);
        Require(player.G_On == sign && Get<bool>(player, "GRAVITY_CTR") == gateAccess,
            "A gravity trigger overlapping the spawn point must not re-toggle on the first physics step.");
        Note($"{player.gameObject.scene.name}: actual checkpoint and HP=0 timed respawn restored inverted gravity and leftward heading");
    }

    private static void Place(Rigidbody2D body, Vector2 position)
    {
        body.position = position;
        body.transform.position = position;
        body.linearVelocity = Vector2.zero;
        Physics2D.SyncTransforms();
        Physics2D.Simulate(Time.fixedDeltaTime);
    }

    private static void Tick(PlayerMove_2D player)
    {
        Call(player, "FixedUpdate");
        Physics2D.Simulate(Time.fixedDeltaTime);
    }

    private static T Get<T>(PlayerMove_2D player, string name) =>
        (T)typeof(PlayerMove_2D).GetField(name, Private).GetValue(player);
    private static void Set(PlayerMove_2D player, string name, object value) =>
        typeof(PlayerMove_2D).GetField(name, Private).SetValue(player, value);
    private static void Call(PlayerMove_2D player, string name) =>
        typeof(PlayerMove_2D).GetMethod(name, Private).Invoke(player, null);
    private static void Note(string message) => observations.Add(message);
    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }
}
#endif
