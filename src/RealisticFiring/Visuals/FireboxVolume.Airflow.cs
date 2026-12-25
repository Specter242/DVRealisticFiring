using RealisticFiring.Core;
using RealisticStackEffects.Core;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    internal sealed partial class FireboxVolume
    {
        // The airflow's smoke under this is not drawn (the shader's own
        // limit for a step with nothing in it); and the smoke's top, a share
        // of the box's height.
        private const float SmokeDrawn = 0.004f;

        // The airflow steps at a fixed rate, and the picture is drawn between
        // its last two steps: its time kept at any frame rate (a frame's step,
        // clamped to 50 ms, ran slow under load, its random pushes changed
        // with the frame rate, and at 144 fps it cost a step a frame). Behind
        // a hitch it catches up this many steps at most and lets the rest go.
        private const float FlowStep = 1f / 30f;
        private const int FlowCatchUp = 4;

        // The airflow is stepped beside the main thread: the steps owed after
        // a quarter second behind a shut door took 2 ms of one frame. Shut,
        // they are shown as soon as they are done, a frame or two on. Through
        // an open door each step is worked out ahead, while the one before it
        // is still being drawn, and so from the fire one step (33 ms) sooner.
        private sealed class FlowWork : BackgroundWork
        {
            public readonly FireboxAirflow Airflow;
            public readonly float[] ColumnBurn;
            public readonly float[] ColumnHeat;
            public readonly float[] ColumnSurface;
            public readonly float[] ColumnSmoke;
            public float Speed;
            public int Steps;
            // What the steps leave for the shader: the maps before the last
            // of them and after it.
            public readonly Color[] BeforeA;
            public readonly Color[] BeforeB;
            public readonly Color[] NowA;
            public readonly Color[] NowB;
            public Vector4 WeightsBefore;
            public Vector4 WeightsNow;
            public bool RestartedA;
            public bool RestartedB;

            public FlowWork(FireboxAirflow airflow)
            {
                Airflow = airflow;
                ColumnBurn = new float[airflow.Across];
                ColumnHeat = new float[airflow.Across];
                ColumnSurface = new float[airflow.Across];
                ColumnSmoke = new float[airflow.Across];
                var cells = airflow.Across * airflow.Up;
                BeforeA = new Color[cells];
                BeforeB = new Color[cells];
                NowA = new Color[cells];
                NowB = new Color[cells];
                Read(BeforeA, BeforeB, out WeightsBefore);
                Read(NowA, NowB, out WeightsNow);
            }

            protected override void Run()
            {
                for (var step = 1; step < Steps; step++)
                    Airflow.Step(FlowStep, ColumnBurn, ColumnHeat, ColumnSurface, Speed, ColumnSmoke);
                Read(BeforeA, BeforeB, out WeightsBefore);
                var restartsA = Airflow.RestartsA;
                var restartsB = Airflow.RestartsB;
                Airflow.Step(FlowStep, ColumnBurn, ColumnHeat, ColumnSurface, Speed, ColumnSmoke);
                RestartedA = Airflow.RestartsA != restartsA;
                RestartedB = Airflow.RestartsB != restartsB;
                Read(NowA, NowB, out WeightsNow);
            }

            // The airflow's maps as they are now: where the gas was at each
            // phase's start, m; where across it was a moment ago, m.
            private void Read(Color[] a, Color[] b, out Vector4 weights)
            {
                for (var j = 0; j < Airflow.Up; j++)
                {
                    for (var i = 0; i < Airflow.Across; i++)
                    {
                        var k = j * Airflow.Across + i;
                        a[k] = new Color(Airflow.PhaseAAcross(i, j), Airflow.PhaseAUp(i, j), Airflow.PhaseBAcross(i, j), Airflow.PhaseBUp(i, j));
                        b[k] = new Color(Airflow.CameFrom(i, j), Airflow.Smoke(i, j), 0f, 0f);
                    }
                }
                weights = new Vector4(Airflow.WeightA, Airflow.WeightB, 0f, 0f);
            }
        }

        private FireboxAirflow airflow;
        private FlowWork flow;
        // Whether the steps being worked out end one step ahead of the picture.
        private bool flowAhead;
        // The steps taken from the worker since the shader's maps last went up.
        private int flowTaken;
        private bool flowFailed;
        private Texture2D flowA;
        private Texture2D flowAPrev;
        private Texture2D flowB;
        private float smokeCeiling = 1f;
        private Color[] flowPixelsB;
        private float flowDue;
        private Vector4 weightsBefore;
        private Vector4 weightsNow;
        private Vector4 flowWeights;
        private bool restartedA;
        private bool restartedB;

        // The airflow over the box's cross-section, and its maps for the shader.
        private void InitAirflow()
        {
            airflow = new FireboxAirflow(boxSize.x, boxSize.y);
            Texture2D FlowTexture(string name) => new Texture2D(airflow.Across, airflow.Up, TextureFormat.RGBAHalf, false, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            flowA = FlowTexture("RealisticFiring flow phases");
            flowAPrev = FlowTexture("RealisticFiring flow phases, a step before");
            flowB = FlowTexture("RealisticFiring flow bend");
            flowPixelsB = new Color[airflow.Across * airflow.Up];
            flow = new FlowWork(airflow);
            weightsBefore = flow.WeightsBefore;
            weightsNow = flow.WeightsNow;
            UploadFlow(false);
        }

        private void DisposeAirflow()
        {
            if (flowA != null)
                Destroy(flowA);
            if (flowAPrev != null)
                Destroy(flowAPrev);
            if (flowB != null)
                Destroy(flowB);
        }

        // Carries the flames on the airflow: has it stepped at its fixed rate,
        // sends the shader its maps after each step, and has it draw them
        // between the last two (_FlowLerp), so nothing goes up between the
        // steps. Behind a shut door (<paramref name="ahead"/> false) the steps
        // owed are shown once they are done (<see cref="ShowFinishedFlow"/>);
        // through an open one, those the step ahead doesn't cover (a frame
        // over 33 ms, the door just opened) are taken here, for the flow never
        // to run back or stand while they are worked out.
        private void Carry(float dt, float speed, float forcing, bool ahead, bool upload)
        {
            flowDue += dt;
            if (flow.Started && (!flowAhead || flowDue >= FlowStep))
            {
                if (flowAhead)
                    flowDue -= FlowStep;
                TakeFlow();
            }
            var steps = 0;
            if (!flow.Started)
            {
                steps = Mathf.Min((int)(flowDue / FlowStep), ahead ? FlowCatchUp - 1 : FlowCatchUp);
                flowDue = Mathf.Min(flowDue - steps * FlowStep, FlowStep);
                if (ahead)
                {
                    if (steps > 0)
                    {
                        StartFlow(steps, speed, forcing, ahead: false);
                        TakeFlow();
                    }
                    steps = 1;
                }
            }
            if (upload && (ahead || steps == 0))
                ShowFlow();
            if (steps > 0)
                StartFlow(steps, speed, forcing, ahead);
        }

        // The steps worked out behind a shut door since its sources were last read.
        private void ShowFinishedFlow()
        {
            if (flowAhead || !flow.Ready)
                return;
            TakeFlow();
            ShowFlow();
        }

        private void TakeFlow()
        {
            var failure = flow.Join();
            if (failure != null && !flowFailed)
            {
                flowFailed = true;
                Main.Mod.Logger.LogException("The firebox's airflow failed", failure);
            }
            flowTaken += flow.Steps;
            weightsBefore = flow.WeightsBefore;
            weightsNow = flow.WeightsNow;
            restartedA = flow.RestartedA;
            restartedB = flow.RestartedB;
        }

        private void ShowFlow()
        {
            if (flowTaken > 0)
                UploadFlow(flowTaken == 1);
            flowTaken = 0;
            var t = Mathf.Min(1f, flowDue / FlowStep);
            // A phase that restarted in the last step is shown as it is now:
            // between its old and new coordinates is nowhere, and its weight
            // is nil there anyway.
            material.SetVector(FlowLerpId, new Vector4(restartedA ? 1f : t, restartedB ? 1f : t, t, 0f));
            flowWeights = Vector4.Lerp(weightsBefore, weightsNow, t);
        }

        // The airflow's maps after a step: where the gas was when each phase
        // began, now (_FlowA) and a step before (_FlowAPrev); where across it
        // was a moment ago and its smoke, now and a step before, together
        // (_FlowB). After one step the map that was now is the one before,
        // so the two swap and only the new one goes up.
        private void UploadFlow(bool oneStep)
        {
            (flowA, flowAPrev) = (flowAPrev, flowA);
            flowA.SetPixels(flow.NowA);
            flowA.Apply(false);
            if (!oneStep)
            {
                flowAPrev.SetPixels(flow.BeforeA);
                flowAPrev.Apply(false);
            }
            // The highest row holding any smoke to speak of, now or a step
            // before, and so the smoke's top (the shader reads between rows).
            var smokeRow = -1;
            for (var k = 0; k < flowPixelsB.Length; k++)
            {
                flowPixelsB[k] = new Color(flow.NowB[k].r, flow.NowB[k].g, flow.BeforeB[k].r, flow.BeforeB[k].g);
                if (flow.NowB[k].g > SmokeDrawn || flow.BeforeB[k].g > SmokeDrawn)
                    smokeRow = Mathf.Max(smokeRow, k / airflow.Across);
            }
            smokeCeiling = smokeRow < 0 ? 0f : Mathf.Clamp01((smokeRow + 1.5f) / airflow.Up);
            flowB.SetPixels(flowPixelsB);
            flowB.Apply(false);
            material.SetTexture(FlowAId, flowA);
            material.SetTexture(FlowAPrevId, flowAPrev);
            material.SetTexture(FlowBId, flowB);
        }

        // Has the airflow stepped from each column across the box: how hard its coal
        // burns (its zones' flames, across the bed's rows), how hot its gas
        // leaves (the more its fresh coal's gas burns, the hotter), and its
        // coal's surface.
        private void StartFlow(int steps, float speed, float forcing, bool ahead)
        {
            for (var i = 0; i < airflow.Across; i++)
            {
                var x = (i + 0.5f) / airflow.Across;
                var burn = 0f;
                var hot = 0f;
                var surface = 0f;
                var smoke = 0f;
                var inBed = 0;
                for (var row = 0; row < 3; row++)
                {
                    var z = (row + 0.5f) / 3f;
                    var bs = bedS.x * x + bedS.y * z + bedS.z;
                    var bt = bedT.x * x + bedT.y * z + bedT.z;
                    if (bs < 0f || bs > 1f || bt < 0f || bt > 1f)
                        continue;
                    var a = ZoneAt(pixelsA, bs, bt);
                    var b = ZoneAt(pixelsB, bs, bt);
                    burn += a.r;
                    hot += a.r * b.r * (0.6f + 0.4f * b.b);
                    surface += a.a;
                    smoke += a.b;
                    inBed++;
                }
                flow.ColumnBurn[i] = inBed > 0 ? burn / inBed : 0f;
                flow.ColumnHeat[i] = inBed > 0 ? hot / inBed : 0f;
                flow.ColumnSurface[i] = (inBed > 0 ? surface / inBed : grateLevel) * boxSize.y;
                flow.ColumnSmoke[i] = inBed > 0 ? smoke / inBed : 0f;
            }
            airflow.EddySpin = Mathf.Lerp(EddySpinDrifting, EddySpinForced, forcing);
            airflow.EddyRate = EddyRate;
            airflow.EddyGrowthTime = Mathf.Max(0f, EddyGrowthTime);
            airflow.EddyRadius = EddyRadius;
            airflow.EddyLow = EddyLow;
            airflow.EddyHigh = EddyHigh;
            airflow.Period = FlowPeriod;
            flow.Speed = speed;
            flow.Steps = steps;
            flowAhead = ahead;
            flow.Start();
        }

        // A zone texture's value at the bed's (across, along), bilinear between
        // the zones' middles as the shader reads it.
        private static Color ZoneAt(Color[] pixels, float across, float along)
        {
            var fx = Mathf.Clamp(across * GrateLayout.Columns - 0.5f, 0f, GrateLayout.Columns - 1f);
            var fy = Mathf.Clamp(along * GrateLayout.Rows - 0.5f, 0f, GrateLayout.Rows - 1f);
            var x0 = Mathf.Min((int)fx, GrateLayout.Columns - 2);
            var y0 = Mathf.Min((int)fy, GrateLayout.Rows - 2);
            var tx = fx - x0;
            var ty = fy - y0;
            Color P(int c, int r) => pixels[r * GrateLayout.Columns + c];
            return Color.Lerp(Color.Lerp(P(x0, y0), P(x0 + 1, y0), tx), Color.Lerp(P(x0, y0 + 1), P(x0 + 1, y0 + 1), tx), ty);
        }
    }
}
