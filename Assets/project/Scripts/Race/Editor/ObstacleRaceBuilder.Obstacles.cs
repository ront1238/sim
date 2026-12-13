using UnityEngine;
using UnityEngine.Rendering;

namespace ObstacleRace.EditorTools
{
    /// <summary>Obstacles and environment of the generated scene.</summary>
    public static partial class ObstacleRaceBuilder
    {
        static void BuildObstacles()
        {
            BuildSweeper(12f);
            for (int i = 0; i < 3; i++) BuildPendulum(26f + i * 6f, i * 1.07f, i % 2 == 0 ? mHazardRed : mPadPink);
            BuildPit();
            BuildSlalom();
            BuildWindmill(92f, -2.5f, 70f);
            BuildWindmill(99f, 2.5f, -75f);
            BuildSpinner(105f);
            BuildFinalHammers(126f);
            BuildBridges();
            BuildConveyors();
            BuildDoorWall(188f, "DoorWall_A");
            BuildDoorWall(198f, "DoorWall_B");
        }

        static T Moving<T>(string name, Vector3 position) where T : KinematicMover
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(obstacles, false);
            go.transform.position = position;
            Rigidbody rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            return go.AddComponent<T>();
        }

        static Hazard MakeHazard(GameObject go, float knockback, float upward, float minImpact = 0.5f)
        {
            Hazard h = go.AddComponent<Hazard>();
            h.knockbackForce = knockback;
            h.upwardForce = upward;
            h.minImpactSpeed = minImpact;
            return h;
        }

        /// <summary>1. Low spinning bar across the whole track.</summary>
        static void BuildSweeper(float z)
        {
            Rotator rot = Moving<Rotator>("Sweeper", new Vector3(0f, 0f, z));
            rot.axis = Vector3.up;
            rot.degreesPerSecond = 50f;
            MakeHazard(rot.gameObject, 7f, 4.5f);
            Transform t = rot.transform;
            Cyl("Bar", t, new Vector3(0f, 0.6f, z), 0.25f, 11.2f, mHazard, true, AlongX);
            Ball("BarEnd", t, new Vector3(-5.6f, 0.6f, z), 0.38f, mHazardRed, true);
            Ball("BarEnd", t, new Vector3(5.6f, 0.6f, z), 0.38f, mHazardRed, true);
            GameObject hub = Cyl("Hub", t, new Vector3(0f, 0.7f, z), 0.6f, 1.4f, mDark, true);
            hub.AddComponent<Blocker>();
            Cyl("HubCap", t, new Vector3(0f, 1.45f, z), 0.45f, 0.1f, mGlow, false);
            // warning floor ring (static)
            Cyl("SweeperZone", track, new Vector3(0f, 0.004f, z), 5.9f, 0.01f, Mat("SweeperZone", new Color(0.45f, 0.28f, 0.75f), 0.3f), false);
        }

        /// <summary>2. Swinging hammer hanging from a gantry.</summary>
        static void BuildPendulum(float z, float phase, Material headMat)
        {
            const float pivotY = 7.6f;
            // gantry (static)
            Transform gantry = Node("Gantry", track, new Vector3(0f, 0f, z));
            foreach (float side in new[] { -1f, 1f })
            {
                Cyl("Post", gantry, new Vector3(side * 7f, 4.2f, z), 0.35f, 8.4f, mWhite);
                Box("PostFoot", gantry, new Vector3(side * 7f, 0.15f, z), new Vector3(1.1f, 0.3f, 1.1f), mDark, false);
            }
            Box("TopBeam", gantry, new Vector3(0f, 8.1f, z), new Vector3(14.6f, 0.6f, 0.7f), mDark, false);
            Box("TopStripe", gantry, new Vector3(0f, 8.1f, z - 0.36f), new Vector3(14f, 0.3f, 0.02f), mHazard, false);
            Cyl("PivotHub", gantry, new Vector3(0f, pivotY, z), 0.38f, 0.9f, mMetal, false, AlongZ);

            Pendulum p = Moving<Pendulum>("Pendulum", new Vector3(0f, pivotY, z));
            p.axis = Vector3.forward;
            p.amplitude = 52f;
            p.period = 3.2f;
            p.phase = phase;
            MakeHazard(p.gameObject, 9f, 5f);
            Transform t = p.transform;
            Cyl("Arm", t, new Vector3(0f, pivotY - 3f, z), 0.1f, 6f, mMetal, true);
            Cyl("Head", t, new Vector3(0f, 1.1f, z), 0.62f, 1.9f, headMat, true, AlongX);
            Cyl("HeadBandL", t, new Vector3(-0.7f, 1.1f, z), 0.66f, 0.22f, mHazard, false, AlongX);
            Cyl("HeadBandR", t, new Vector3(0.7f, 1.1f, z), 0.66f, 0.22f, mHazard, false, AlongX);
        }

        /// <summary>3. Water pit with two ferry platforms moving in opposite phase.</summary>
        static void BuildPit()
        {
            const float pitStart = 46f;
            const float pitEnd = 62f;
            const float platformLen = 6f;
            float center = (pitStart + pitEnd) * 0.5f;
            float travel = (pitEnd - pitStart - platformLen) * 0.5f;

            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float x = side * 3.25f;
                Oscillator osc = Moving<Oscillator>("Ferry_" + (i == 0 ? "L" : "R"), new Vector3(x, -0.3f, center));
                osc.offset = new Vector3(0f, 0f, travel);
                osc.period = 6f;
                osc.sharpness = 1f; // smooth velocity through mid-course; no cusp in ferry motion
                osc.symmetric = true;
                osc.phase = i == 0 ? 0f : 3f;
                BoxCollider bc = osc.gameObject.AddComponent<BoxCollider>();
                bc.size = new Vector3(5.8f, 0.6f, platformLen);
                FerryPlatform ferry = osc.gameObject.AddComponent<FerryPlatform>();
                ferry.nearBank = pitStart;
                ferry.farBank = pitEnd;
                Transform t = osc.transform;
                Box("Deck", t, new Vector3(x, -0.3f, center), new Vector3(5.8f, 0.6f, platformLen), mPlatform, false);
                Box("EdgeFront", t, new Vector3(x, 0.005f, center - platformLen * 0.5f + 0.15f), new Vector3(5.8f, 0.02f, 0.3f), mHazard, false);
                Box("EdgeBack", t, new Vector3(x, 0.005f, center + platformLen * 0.5f - 0.15f), new Vector3(5.8f, 0.02f, 0.3f), mHazard, false);
                Box("Float", t, new Vector3(x, -0.9f, center), new Vector3(5.2f, 0.6f, platformLen - 0.6f), mDark, false);
            }

            // divider between the ferries: racers leave the middle lane before the pit
            GameObject divider = Box("PitDivider", track, new Vector3(0f, -1.05f, 53.5f), new Vector3(0.6f, 4.3f, 19f), mRail);
            divider.AddComponent<Blocker>();
            Cyl("DividerTop", track, new Vector3(0f, 1.1f, 53.5f), 0.32f, 19f, mRailTop, false, AlongZ);
            for (float z = 44.5f; z < 63f; z += 3f)
                Ball("DividerLight", track, new Vector3(0f, 1.45f, z), 0.18f, mGlow, false);

            // pit walls
            Box("PitWallNear", decor, new Vector3(0f, -1.9f, pitStart - 0.25f), new Vector3(HalfWidth * 2f, 2.6f, 0.5f), mDark, false);
            Box("PitWallFar", decor, new Vector3(0f, -1.9f, pitEnd + 0.25f), new Vector3(HalfWidth * 2f, 2.6f, 0.5f), mDark, false);
        }

        /// <summary>4. Padded barriers to steer around + side pistons.</summary>
        static void BuildSlalom()
        {
            Barrier(new Vector3(-3.6f, 0f, 67f), 5.3f, mPadPink);
            Barrier(new Vector3(3.6f, 0f, 73f), 5.3f, mPadCyan);
            Barrier(new Vector3(0f, 0f, 79f), 5.2f, mPadLime);
            foreach (float x in new[] { -4.3f, 4.3f })
            {
                GameObject post = Cyl("BumperPost", track, new Vector3(x, 0.7f, 85.3f), 0.6f, 1.4f, mPadOrange);
                post.AddComponent<Blocker>();
                Cyl("BumperPostTop", track, new Vector3(x, 1.42f, 85.3f), 0.5f, 0.06f, mGlow, false);
            }
            Piston(70f, 1f, 0f);
            Piston(76f, -1f, 1.3f);
        }

        static void Barrier(Vector3 basePos, float width, Material pad)
        {
            GameObject b = Box("Barrier", track, basePos + new Vector3(0f, 0.55f, 0f), new Vector3(width, 1.1f, 0.6f), pad);
            b.AddComponent<Blocker>();
            Cyl("BarrierTop", b.transform.parent, basePos + new Vector3(0f, 1.1f, 0f), 0.32f, width, mRailTop, false, AlongX);
            Box("BarrierStripe", b.transform.parent, basePos + new Vector3(0f, 0.55f, -0.31f), new Vector3(width, 0.25f, 0.02f), mHazard, false);
        }

        static void Piston(float z, float side, float phase)
        {
            // side = +1: piston on the right wall pushing left; -1: left wall pushing right
            float baseX = side * 7.6f;
            Oscillator osc = Moving<Oscillator>("Piston", new Vector3(baseX, 0.8f, z));
            osc.offset = new Vector3(-side * 4.7f, 0f, 0f);
            osc.symmetric = false;
            osc.period = 2.8f;
            osc.sharpness = 3f;
            osc.phase = phase;
            MakeHazard(osc.gameObject, 9f, 3.5f);
            Transform t = osc.transform;
            Box("Ram", t, new Vector3(baseX, 0.8f, z), new Vector3(1.6f, 1.3f, 1.6f), mHazard, true);
            Box("Pad", t, new Vector3(baseX - side * 0.85f, 0.8f, z), new Vector3(0.12f, 1.4f, 1.7f), mHazardRed, false);
            Cyl("Rod", t, new Vector3(baseX + side * 3.45f, 0.8f, z), 0.18f, 5.5f, mMetal, false, AlongX);
            // housing (static)
            Box("PistonHousing", decor, new Vector3(side * 11.3f, 0.8f, z), new Vector3(5.2f, 2f, 2.4f), mDark, false);
            Box("PistonHousingTop", decor, new Vector3(side * 11.3f, 1.85f, z), new Vector3(5.3f, 0.12f, 2.5f), mHazard, false);
            Box("PistonDeck", decor, new Vector3(side * 10f, -0.75f, z), new Vector3(7.4f, 1.5f, 3f), mDark, false);
        }

        /// <summary>5. Windmill with four blades sweeping across half of the track.</summary>
        static void BuildWindmill(float z, float hubX, float speed)
        {
            const float hubY = 4.7f;
            float side = Mathf.Sign(hubX);
            // static mount: tower outside the rail + axle
            Cyl("WindmillTower", decor, new Vector3(side * 7.3f, 2.6f, z + 0.6f), 0.45f, 5.2f, mWhite, false);
            Cyl("WindmillAxle", decor, new Vector3((side * 7.3f + hubX) * 0.5f, hubY, z + 0.6f), 0.22f, Mathf.Abs(side * 7.3f - hubX), mMetal, false, AlongX);
            Cyl("WindmillShaft", decor, new Vector3(hubX, hubY, z + 0.35f), 0.3f, 0.5f, mMetal, false, AlongZ);

            Rotator rot = Moving<Rotator>("Windmill", new Vector3(hubX, hubY, z));
            rot.axis = Vector3.forward;
            rot.degreesPerSecond = speed;
            MakeHazard(rot.gameObject, 8f, 6f);
            Transform t = rot.transform;
            Ball("Hub", t, new Vector3(hubX, hubY, z), 0.6f, mHazardRed, false);
            for (int i = 0; i < 4; i++)
            {
                Quaternion q = Quaternion.Euler(0f, 0f, i * 90f + 45f);
                Vector3 dir = q * Vector3.up;
                Material m = i % 2 == 0 ? mHazard : mPadPink;
                Box("Blade", t, new Vector3(hubX, hubY, z) + dir * 2.4f, new Vector3(0.7f, 4.1f, 0.45f), m, true, q);
                Ball("BladeTip", t, new Vector3(hubX, hubY, z) + dir * 4.45f, 0.38f, mWhite, false);
            }
        }

        /// <summary>6. Low cross spinner in the middle of the track.</summary>
        static void BuildSpinner(float z)
        {
            Rotator rot = Moving<Rotator>("Spinner", new Vector3(0f, 0f, z));
            rot.axis = Vector3.up;
            rot.degreesPerSecond = -110f;
            MakeHazard(rot.gameObject, 8f, 4f);
            Transform t = rot.transform;
            Box("ArmA", t, new Vector3(0f, 0.55f, z), new Vector3(5.2f, 0.4f, 0.4f), mHazard, true);
            Box("ArmB", t, new Vector3(0f, 0.55f, z), new Vector3(0.4f, 0.4f, 5.2f), mHazard, true);
            GameObject hub = Cyl("Hub", t, new Vector3(0f, 0.7f, z), 0.55f, 1.4f, mHazardRed, true);
            hub.AddComponent<Blocker>();
            Cyl("SpinnerZone", track, new Vector3(0f, 0.004f, z), 2.9f, 0.01f, Mat("SpinnerZone", new Color(0.8f, 0.3f, 0.5f), 0.3f), false);
        }

        /// <summary>7. Two rotating hammers on the final platform.</summary>
        static void BuildFinalHammers(float z)
        {
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * 3f;
                Cyl("HammerBase", track, new Vector3(x, TopY + 0.1f, z), 0.7f, 0.2f, mDark, false);
                Rotator rot = Moving<Rotator>("RotatingHammer", new Vector3(x, TopY, z));
                rot.axis = Vector3.up;
                rot.degreesPerSecond = side * 120f;
                MakeHazard(rot.gameObject, 9f, 5f);
                Transform t = rot.transform;
                GameObject post = Cyl("Post", t, new Vector3(x, TopY + 1f, z), 0.32f, 2f, mMetal, true);
                post.AddComponent<Blocker>();
                Box("Arm", t, new Vector3(x + 1.3f, TopY + 1.2f, z), new Vector3(2.6f, 0.22f, 0.22f), mMetal, false);
                Cyl("HammerHead", t, new Vector3(x + 2.6f, TopY + 1.2f, z), 0.55f, 1.4f, mHazardRed, true, AlongZ);
                Cyl("HammerBand", t, new Vector3(x + 2.6f, TopY + 1.2f, z), 0.58f, 0.3f, mHazard, false, AlongZ);
            }
        }

        /// <summary>V2: three narrow bridges over the water with sweeping bars. Knocked off = eliminated.</summary>
        static void BuildBridges()
        {
            const float z0 = 134f, z1 = 160f;
            Material deck = Mat("BridgeDeck", new Color(0.35f, 0.8f, 1f), 0.45f);
            foreach (float x in new[] { -3f, 0f, 3f })
            {
                Box("Bridge", track, new Vector3(x, TopY - 0.25f, (z0 + z1) * 0.5f), new Vector3(2.4f, 0.5f, z1 - z0), deck);
                foreach (float s in new[] { -1f, 1f })
                    Box("BridgeEdge", track, new Vector3(x + s * 1.15f, TopY + 0.005f, (z0 + z1) * 0.5f), new Vector3(0.1f, 0.02f, z1 - z0), mHazard, false);
                for (float z = z0 + 4f; z < z1; z += 7f)
                    Cyl("BridgePier", decor, new Vector3(x, (TopY - 0.5f - 3.4f) * 0.5f, z), 0.3f, TopY + 2.9f, mMetal, false);
            }
            BuildBridgeSweeper(-1.5f, 143f, 75f);
            BuildBridgeSweeper(1.5f, 152f, -85f);
        }

        static void BuildBridgeSweeper(float x, float z, float speed)
        {
            Cyl("SweeperPillar", decor, new Vector3(x, (TopY + 1.1f - 3.4f) * 0.5f, z), 0.22f, TopY + 1.1f + 3.4f, mDark, false);
            Rotator rot = Moving<Rotator>("BridgeSweeper", new Vector3(x, TopY, z));
            rot.axis = Vector3.up;
            rot.degreesPerSecond = speed;
            MakeHazard(rot.gameObject, 4.5f, 2.5f);
            Transform t = rot.transform;
            Box("Arm", t, new Vector3(x, TopY + 0.6f, z), new Vector3(5.6f, 0.3f, 0.3f), mHazardRed);
            Ball("ArmEnd", t, new Vector3(x - 2.8f, TopY + 0.6f, z), 0.3f, mHazard, true);
            Ball("ArmEnd", t, new Vector3(x + 2.8f, TopY + 0.6f, z), 0.3f, mHazard, true);
            Cyl("SweeperCap", t, new Vector3(x, TopY + 0.85f, z), 0.35f, 0.25f, mGlow, false);
        }

        /// <summary>V2: four conveyor belts, the outer ones push forward, the inner ones backward.</summary>
        static void BuildConveyors()
        {
            const float z0 = 160f, z1 = 182f;
            float w = HalfWidth * 2f / 4f;
            for (int i = 0; i < 4; i++)
            {
                float x = -HalfWidth + w * (i + 0.5f);
                bool forward = i == 0 || i == 3;
                Material m = Mat(forward ? "BeltForward" : "BeltBackward", forward ? new Color(0.3f, 0.9f, 0.45f) : new Color(1f, 0.4f, 0.35f), 0.4f, 0f, texStripes);
                GameObject belt = Box("ConveyorBelt", track, new Vector3(x, TopY - 0.25f, (z0 + z1) * 0.5f), new Vector3(w, 0.5f, z1 - z0), m);
                SurfaceFlow flow = belt.AddComponent<SurfaceFlow>();
                flow.velocity = new Vector3(0f, 0f, forward ? 2.4f : -2f);
                flow.textureScale = 0.25f;
                for (float z = z0 + 3f; z < z1; z += 8f)
                    Cyl("BeltPier", decor, new Vector3(x, (TopY - 0.5f - 3.4f) * 0.5f, z), 0.3f, TopY + 2.9f, mMetal, false);
            }
        }

        /// <summary>V2: wall of five doors; two random ones break, the others bounce racers back.</summary>
        static void BuildDoorWall(float z, string name)
        {
            Transform wall = Node(name, obstacles, new Vector3(0f, TopY, z));
            wall.gameObject.AddComponent<DoorWall>().breakableCount = 2;
            const float post = 0.2f, height = 2.6f;
            float door = (HalfWidth * 2f - post * 6f) / 5f;
            Material doorMat = Mat("Door", new Color(0.55f, 0.35f, 0.95f), 0.5f);
            for (int i = 0; i <= 5; i++)
            {
                float px = -HalfWidth + post * 0.5f + i * (door + post);
                GameObject p = Box("DoorPost", wall, new Vector3(px, TopY + height * 0.5f, z), new Vector3(post, height, 0.5f), mDark);
                p.AddComponent<Blocker>();
            }
            Box("DoorLintel", wall, new Vector3(0f, TopY + height + 0.25f, z), new Vector3(HalfWidth * 2f, 0.5f, 0.6f), mBanner, false);
            for (int i = 0; i < 5; i++)
            {
                float dx = -HalfWidth + post + door * 0.5f + i * (door + post);
                GameObject d = Box("Door" + i, wall, new Vector3(dx, TopY + height * 0.5f, z), new Vector3(door - 0.04f, height - 0.05f, 0.3f), doorMat);
                d.AddComponent<BreakableDoor>();
            }
        }

        // ------------------------------------------------------------------ environment

        static void BuildEnvironment()
        {
            // flags and balloons along the track
            Material[] flagMats = { mPadPink, mPadCyan, mPadLime, mPadOrange, mBanner };
            int k = 0;
            for (float z = -12f; z < EndZ - 2f; z += 12f)
            {
                if (z > 44f && z < 64f) continue;
                if (z > 132f && z < 162f) continue; // bridges over the water
                float baseY = z > 118f ? TopY : z > 110f ? (z - 110f) / 8f * TopY : 0f;
                foreach (float side in new[] { -1f, 1f })
                {
                    float x = side * 7.4f;
                    Cyl("FlagPole", decor, new Vector3(x, baseY + 1.9f, z), 0.06f, 3.8f, mMetal, false);
                    Box("Flag", decor, new Vector3(x - side * 0.55f, baseY + 3.3f, z), new Vector3(1.1f, 0.7f, 0.04f), flagMats[k % flagMats.Length], false);
                    k++;
                }
            }

            for (int i = 0; i < 14; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                Vector3 p = new Vector3(side * Range(8.5f, 10f), Range(4.5f, 7.5f), Range(-10f, EndZ - 10f));
                Oscillator bob = Moving<Oscillator>("Balloon", p);
                bob.transform.SetParent(decor, true);
                bob.offset = new Vector3(0f, Range(0.3f, 0.6f), 0f);
                bob.period = Range(3f, 5f);
                bob.phase = Range(0f, 5f);
                Ball("BalloonBody", bob.transform, p, 0.55f, flagMats[i % flagMats.Length], false);
                Cyl("BalloonString", bob.transform, p + Vector3.down * 1.6f, 0.015f, 2.2f, mWhite, false);
            }

            BuildIslands();
            BuildStands();
            BuildBillboard();
        }

        static void BuildIslands()
        {
            Transform parent = Node("Islands", decor, Vector3.zero);
            for (int i = 0; i < 18; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                Vector3 p = new Vector3(side * Range(32f, 80f), Range(-2.6f, 3f), Range(-40f, 190f));
                float r = Range(4f, 9f);
                Transform island;
                if (i % 3 == 0)
                {
                    Oscillator bob = Moving<Oscillator>("FloatingIsland", p);
                    bob.transform.SetParent(parent, true);
                    bob.offset = new Vector3(0f, Range(0.4f, 0.9f), 0f);
                    bob.period = Range(6f, 10f);
                    bob.phase = Range(0f, 10f);
                    island = bob.transform;
                }
                else
                {
                    island = Node("Island", parent, p);
                }
                Cyl("Rock", island, p + Vector3.down * 1.6f, r * 0.85f, 3f, mDirt, false);
                Cyl("RockBottom", island, p + Vector3.down * 3.8f, r * 0.5f, 2.2f, mDirt, false);
                Cyl("Grass", island, p + Vector3.up * 0.05f, r, 0.3f, mGrass, false);
                int trees = 1 + (i % 3);
                for (int j = 0; j < trees; j++)
                {
                    Vector3 tp = p + new Vector3(Range(-r * 0.6f, r * 0.6f), 0.2f, Range(-r * 0.6f, r * 0.6f));
                    float h = Range(2.2f, 4f);
                    Cyl("Trunk", island, tp + Vector3.up * h * 0.5f, 0.22f, h, mTrunk, false);
                    Ball("Leaves", island, tp + Vector3.up * (h + 0.6f), Range(1.2f, 1.8f), mLeaves, false);
                    Ball("Leaves", island, tp + Vector3.up * (h + 1.5f) + Vector3.right * 0.4f, Range(0.8f, 1.2f), mLeaves, false);
                }
            }
        }

        static void BuildStands()
        {
            Transform stands = Node("Stands", decor, new Vector3(13f, 0f, 197f));
            Box("StandBase", stands, new Vector3(14.5f, -1.4f, 197f), new Vector3(10f, 3.8f, 34f), mDark, false);
            Material[] shirts =
            {
                Mat("Fan_Red", new Color(0.92f, 0.25f, 0.22f), 0.3f), Mat("Fan_Blue", new Color(0.2f, 0.5f, 0.95f), 0.3f),
                Mat("Fan_Yellow", new Color(1f, 0.8f, 0.15f), 0.3f), Mat("Fan_Green", new Color(0.3f, 0.8f, 0.35f), 0.3f),
                Mat("Fan_Purple", new Color(0.6f, 0.35f, 0.9f), 0.3f), Mat("Fan_White", new Color(0.92f, 0.92f, 0.95f), 0.3f)
            };
            Material skin = Mat("Fan_Skin", new Color(0.95f, 0.78f, 0.62f), 0.3f);
            for (int tier = 0; tier < 4; tier++)
            {
                float top = 0.9f + tier * 0.8f;
                float x0 = 10f + tier * 2f;
                Box("Tier" + tier, stands, new Vector3((x0 + 19.5f) * 0.5f, (top + 0.5f) * 0.5f, 197f), new Vector3(19.5f - x0, top - 0.5f, 34f), mStand, false);
                for (float z = 181.5f; z < 213f; z += 1.5f)
                {
                    if (rng.NextDouble() < 0.18) continue;
                    Vector3 p = new Vector3(x0 + 1f + Range(-0.2f, 0.2f), top, z + Range(-0.2f, 0.2f));
                    Oscillator fan = Moving<Oscillator>("Fan", p);
                    fan.transform.SetParent(stands, true);
                    fan.offset = new Vector3(0f, Range(0.12f, 0.3f), 0f);
                    fan.symmetric = false;
                    fan.period = Range(0.55f, 1.1f);
                    fan.phase = Range(0f, 2f);
                    Material shirt = shirts[rng.Next(shirts.Length)];
                    Prim(PrimitiveType.Capsule, "Body", fan.transform, p + Vector3.up * 0.65f, Quaternion.identity, new Vector3(0.55f, 0.6f, 0.55f), shirt, false);
                    Ball("Head", fan.transform, p + Vector3.up * 1.48f, 0.22f, skin, false);
                    if (rng.NextDouble() < 0.4)
                        Box("Arms", fan.transform, p + Vector3.up * 1.45f, new Vector3(0.12f, 0.12f, 0.9f), shirt, false, Quaternion.Euler(0f, 0f, 0f));
                }
            }
            Box("StandRoof", stands, new Vector3(16f, 6.8f, 197f), new Vector3(8f, 0.3f, 35f), mBanner, false, Quaternion.Euler(0f, 0f, -8f));
            for (float z = 180f; z <= 214f; z += 8.5f)
                Cyl("RoofPost", stands, new Vector3(19.3f, 3.3f, z), 0.2f, 6.6f, mWhite, false);
        }

        static void BuildBillboard()
        {
            Transform board = Node("Billboard", decor, new Vector3(-16f, 0f, 10f));
            Quaternion yaw = Quaternion.Euler(0f, -60f, 0f);
            Vector3 c = new Vector3(-16f, 7f, 14f);
            Cyl("BoardLegL", board, c + yaw * new Vector3(-4f, -5f, 0.3f), 0.3f, 8f, mDark, false);
            Cyl("BoardLegR", board, c + yaw * new Vector3(4f, -5f, 0.3f), 0.3f, 8f, mDark, false);
            Box("Board", board, c, new Vector3(13f, 4.2f, 0.4f), mBannerBlue, false, yaw);
            Box("BoardFrame", board, c + yaw * new Vector3(0f, 0f, 0.05f), new Vector3(13.6f, 4.8f, 0.3f), mGlow, false, yaw);
            Label("OBSTACLE\nRACE", board, c + yaw * new Vector3(0f, 0f, -0.25f), -60f, 0.12f, Color.white);
        }
    }
}
