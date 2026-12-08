using UnityEngine;
using Velo.StumbleHome.Core;
using Velo.StumbleHome.Obstacles;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.UI
{
    /// <summary>
    /// Phase 1 프로토타입 HUD. IMGUI(OnGUI)만 쓰므로 Canvas·폰트 에셋 없이 즉시 뜬다.
    /// 폰트 누락(한글 두부) 문제를 피하려고 화면 문구는 ASCII 영문으로 둔다.
    /// 출시 UI는 uGUI/UI Toolkit으로 새로 만든다.
    /// </summary>
    public sealed class PrototypeHUD : MonoBehaviour
    {
        [SerializeField] private DrunkPlayerController player;
        [SerializeField] private GameTimer timer;
        [SerializeField] private Transform homeMarker;
        [SerializeField] private StageCheckpoints checkpoints;

        private CoursePath _coursePath;

        private static readonly Color PanelColor = new Color(0.04f, 0.05f, 0.07f, 0.66f);
        private static readonly Color AccentColor = new Color(0.13f, 0.77f, 0.37f);
        private static readonly Color WarnColor = new Color(0.98f, 0.75f, 0.18f);
        private static readonly Color OrangeColor = new Color(0.98f, 0.52f, 0.10f);
        private static readonly Color DangerColor = new Color(0.92f, 0.26f, 0.26f);
        private static readonly Color DimColor = new Color(0.72f, 0.78f, 0.86f);

        private GUIStyle _title;
        private GUIStyle _label;
        private GUIStyle _small;
        private GUIStyle _time;
        private GUIStyle _center;
        private GUIStyle _huge;
        private bool _stylesReady;

        public void Configure(DrunkPlayerController playerRef, GameTimer timerRef, Transform homeRef, StageCheckpoints checkpointsRef = null, CoursePath coursePath = null)
        {
            player = playerRef;
            timer = timerRef;
            homeMarker = homeRef;
            // 네트워크 쪽에서 다시 Configure할 때(NetworkPlayer)는 체크포인트·코스 없이 부르므로
            // 이미 잡혀 있는 참조를 지우지 않는다.
            if (checkpointsRef != null) checkpoints = checkpointsRef;
            if (coursePath != null) _coursePath = coursePath;
        }

        private void OnGUI()
        {
            if (player == null) return;

            float scale = Mathf.Clamp(Screen.height / 900f, 0.8f, 2f);
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;

            if (!_stylesReady) BuildStyles();

            DrawStatusPanel();
            DrawTimer(width);
            DrawObjectives(width);
            DrawControls(height);
            DrawStateMessage(width, height);
            DrawSprintFatigue(width, height);
            DrawFallToast(width, height);
            DrawCheckpointToast(width, height);

            if (player.IsRoundOver) DrawRoundOver(width, height);
        }

        private void DrawStatusPanel()
        {
            Rect panel = new Rect(16f, 16f, 300f, 118f);
            DrawRect(panel, PanelColor);

            GUI.Label(new Rect(panel.x + 14f, panel.y + 8f, 280f, 22f), "STUMBLE HOME  /  PHASE 1", _title);

            DrunkMeter meter = player.Meter;
            float bac = meter != null ? meter.Bac : 0f;
            string stage = meter != null ? StageLabel(meter.CurrentStage) : "N/A";

            GUI.Label(new Rect(panel.x + 14f, panel.y + 34f, 170f, 20f), $"BAC {bac:0}", _label);
            GUI.Label(new Rect(panel.x + 150f, panel.y + 34f, 140f, 20f), stage, _small);

            Rect bacBar = new Rect(panel.x + 14f, panel.y + 58f, 272f, 12f);
            Color bacColor = meter != null && meter.IsSoberBuffActive ? AccentColor : (bac >= 80f ? DangerColor : bac >= 60f ? WarnColor : new Color(0.55f, 0.45f, 0.9f));
            DrawBar(bacBar, bac / 100f, bacColor, new Color(1f, 1f, 1f, 0.12f));

            GUI.Label(new Rect(panel.x + 14f, panel.y + 74f, 160f, 20f), "BALANCE", _small);
            Rect balanceBar = new Rect(panel.x + 14f, panel.y + 94f, 272f, 8f);
            DrawRect(balanceBar, new Color(1f, 1f, 1f, 0.12f));
            float center = balanceBar.x + balanceBar.width * 0.5f;
            float half = balanceBar.width * 0.5f;
            float balance = Mathf.Clamp(player.Balance, -1f, 1f);
            Color balanceColor = Mathf.Abs(balance) > 0.7f ? DangerColor : AccentColor;
            if (balance >= 0f) DrawRect(new Rect(center, balanceBar.y, half * balance, balanceBar.height), balanceColor);
            else DrawRect(new Rect(center + half * balance, balanceBar.y, -half * balance, balanceBar.height), balanceColor);
            DrawRect(new Rect(center - 1f, balanceBar.y - 2f, 2f, balanceBar.height + 4f), new Color(1f, 1f, 1f, 0.55f));
        }

        /// <summary>
        /// 집까지 남은 거리. 꺾이는 코스에서는 직선거리가 아니라 코스 위 남은 거리를 쓴다.
        /// 코스 경로가 없으면(옛 씬) 현관문까지 직선거리로 대신한다.
        /// </summary>
        private float RemainingDistance()
        {
            if (_coursePath != null && _coursePath.Count > 0) return _coursePath.RemainingFrom(player.BodyPosition);
            return homeMarker != null ? Vector3.Distance(player.BodyPosition, homeMarker.position) : 0f;
        }

        private void DrawTimer(float width)
        {
            string text = timer != null ? timer.Formatted : "--:--";
            Color color = DimColor;
            if (timer != null && timer.Remaining <= 60f) color = DangerColor;
            else if (timer != null && timer.Remaining <= 120f) color = WarnColor;

            _time.normal.textColor = color;
            GUI.Label(new Rect(width * 0.5f - 150f, 14f, 300f, 52f), text, _time);
        }

        private void DrawObjectives(float width)
        {
            Rect panel = new Rect(width - 236f, 16f, 220f, 152f);
            DrawRect(panel, PanelColor);

            float distance = RemainingDistance();
            GUI.Label(new Rect(panel.x + 14f, panel.y + 8f, 200f, 22f), $"HOME  {distance:0} m", _label);

            if (checkpoints != null)
            {
                _small.normal.textColor = checkpoints.ReachedCount > 0 ? AccentColor : DimColor;
                GUI.Label(new Rect(panel.x + 14f, panel.y + 32f, 200f, 20f), $"CHECKPOINT  {checkpoints.ReachedCount}/{checkpoints.TotalCount}", _small);
            }

            if (player.Meter != null && player.Meter.IsSoberBuffActive)
            {
                _small.normal.textColor = DimColor;
                GUI.Label(new Rect(panel.x + 14f, panel.y + 54f, 200f, 20f), $"SOBER PILL  {player.Meter.SoberBuffRemaining:0.0}s", _small);
            }
            else if (player.Meter != null && player.Meter.IsVulnerable)
            {
                _small.normal.textColor = DimColor;
                GUI.Label(new Rect(panel.x + 14f, panel.y + 54f, 200f, 20f), "VULNERABLE", _small);
            }
            else
            {
                _small.normal.textColor = DimColor;
                GUI.Label(new Rect(panel.x + 14f, panel.y + 54f, 200f, 20f), player.PunchCooldownRemaining > 0f
                    ? $"PUNCH  {player.PunchCooldownRemaining:0.0}s"
                    : "PUNCH  READY", _small);
            }

            _small.normal.textColor = DimColor;
            GUI.Label(new Rect(panel.x + 14f, panel.y + 76f, 200f, 20f), $"HITS  {PrototypeDummy.TotalHits}", _small);
            GUI.Label(new Rect(panel.x + 14f, panel.y + 96f, 200f, 20f), $"FALLS  {player.FallCount}", _small);

            if (AlleyPolice.AnyAlerted)
            {
                _small.normal.textColor = DangerColor;
                GUI.Label(new Rect(panel.x + 14f, panel.y + 118f, 200f, 20f), $"COPS ALERT  {AlleyPolice.AlertedCount}", _small);
            }
            else
            {
                _small.normal.textColor = DimColor;
                GUI.Label(new Rect(panel.x + 14f, panel.y + 118f, 200f, 20f), timer != null && timer.IsExpired ? "DOOR LOCKED" : "GET HOME", _small);
            }

            _small.normal.textColor = DimColor;
            GUI.Label(new Rect(panel.x + 14f, panel.y + 130f, 200f, 18f), "R  back to checkpoint", _small);
        }

        private void DrawControls(float height)
        {
            string[] lines =
            {
                "WASD  move/steer   SPACE balance (hold)",
                "SHIFT sprint       E   grab pole",
                "LMB   punch / throw   F/RMB kick",
                "Q     wasa-bari (neck clinch + leg trip)",
                "G     lift - press to pick up, press again to put down",
                "X     throw up     carrying: LMB = throw behind",
                "R  checkpoint   1  drink   2  sober pill"
            };

            Rect panel = new Rect(16f, height - 16f - (lines.Length * 19f + 14f), 400f, lines.Length * 19f + 14f);
            DrawRect(panel, PanelColor);

            for (int i = 0; i < lines.Length; i++)
            {
                GUI.Label(new Rect(panel.x + 12f, panel.y + 8f + i * 19f, 380f, 18f), lines[i], _small);
            }
        }

        private void DrawStateMessage(float width, float height)
        {
            string message = null;
            Color color = DimColor;

            if (player.CurrentState == DrunkPlayerController.MotionState.Falling)
            {
                message = "DOWN  -  getting up...";
                color = DangerColor;
            }
            else if (player.IsTased)
            {
                message = "TASERED";
                color = DangerColor;
            }
            else if (player.CurrentState == DrunkPlayerController.MotionState.Stunned)
            {
                message = "STUNNED";
                color = DangerColor;
            }
            else if (player.Meter != null && player.Meter.IsVulnerable)
            {
                message = "THROWING UP  -  vulnerable";
                color = WarnColor;
            }
            else if (player.CurrentState == DrunkPlayerController.MotionState.GettingUp)
            {
                message = "GETTING UP";
                color = WarnColor;
            }
            else if (player.IsCarrying)
            {
                message = "CARRYING  -  LMB to throw";
                color = AccentColor;
            }

            if (message == null) return;

            _center.normal.textColor = color;
            GUI.Label(new Rect(width * 0.5f - 260f, height - 190f, 520f, 34f), message, _center);
        }

        /// <summary>
        /// 휘청 게이지 — 계속 달려 숨이 찰수록 차오르고, 가득 차면 발이 꼬여 앞으로 자빠진다.
        /// 달리지 않으면 사라지므로 평소 화면을 가리지 않는다.
        /// </summary>
        private void DrawSprintFatigue(float width, float height)
        {
            float fatigue = Mathf.Clamp01(player.SprintFatigue);
            if (fatigue <= 0.12f) return;

            Rect bar = new Rect(width * 0.5f - 130f, height - 84f, 260f, 9f);
            DrawRect(new Rect(bar.x - 2f, bar.y - 2f, bar.width + 4f, bar.height + 4f), new Color(0f, 0f, 0f, 0.5f));
            DrawRect(bar, new Color(1f, 1f, 1f, 0.14f));

            // 차오를수록 노랑 → 주황 → 빨강.
            Color fill = fatigue < 0.5f
                ? Color.Lerp(WarnColor, OrangeColor, fatigue / 0.5f)
                : Color.Lerp(OrangeColor, DangerColor, (fatigue - 0.5f) / 0.5f);

            bool critical = fatigue >= 0.82f;
            if (critical) fill.a = 0.62f + 0.38f * Mathf.Abs(Mathf.Sin(Time.time * 9f));
            DrawRect(new Rect(bar.x, bar.y, bar.width * fatigue, bar.height), fill);

            if (!critical) return;

            _small.normal.textColor = DangerColor;
            _small.alignment = TextAnchor.UpperCenter;
            GUI.Label(new Rect(width * 0.5f - 130f, bar.y - 22f, 260f, 20f), "STUMBLING!", _small);
            _small.alignment = TextAnchor.UpperLeft;
        }

        private void DrawFallToast(float width, float height)
        {
            float elapsed = player.TimeSinceLastFall;
            if (elapsed > 3.5f || string.IsNullOrEmpty(player.LastFallReason)) return;

            float alpha = Mathf.Clamp01(1f - (elapsed - 2.5f));
            Color color = DimColor;
            color.a = alpha;

            _center.normal.textColor = color;
            GUI.Label(new Rect(width * 0.5f - 300f, height * 0.28f, 600f, 34f), $"\"{player.LastFallReason}\"", _center);
        }

        private void DrawCheckpointToast(float width, float height)
        {
            if (checkpoints == null) return;
            float elapsed = checkpoints.TimeSinceLastMessage;
            if (elapsed > 2.6f || string.IsNullOrEmpty(checkpoints.LastMessage)) return;

            Color color = AccentColor;
            color.a = Mathf.Clamp01(1f - (elapsed - 1.6f));
            _center.normal.textColor = color;
            GUI.Label(new Rect(width * 0.5f - 260f, height * 0.36f, 520f, 34f), checkpoints.LastMessage, _center);
        }

        private void DrawRoundOver(float width, float height)
        {
            DrawRect(new Rect(0f, 0f, width, height), new Color(0f, 0f, 0f, 0.45f));

            bool success = player.RoundSucceeded;
            _huge.normal.textColor = success ? AccentColor : DangerColor;
            GUI.Label(new Rect(width * 0.5f - 400f, height * 0.42f, 800f, 70f), success ? "HOME AT LAST" : "TIME'S UP", _huge);

            _center.normal.textColor = DimColor;
            GUI.Label(new Rect(width * 0.5f - 400f, height * 0.42f + 66f, 800f, 32f),
                success ? "You made it to the front door." : "The door is locked. Press Play again to retry.", _center);
        }

        private void BuildStyles()
        {
            _title = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperLeft
            };
            _title.normal.textColor = AccentColor;

            _label = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold };
            _label.normal.textColor = new Color(0.95f, 0.97f, 1f);

            _small = new GUIStyle(GUI.skin.label) { fontSize = 13 };
            _small.normal.textColor = DimColor;

            _time = new GUIStyle(GUI.skin.label)
            {
                fontSize = 40,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperCenter
            };
            _time.normal.textColor = DimColor;

            _center = new GUIStyle(GUI.skin.label)
            {
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperCenter
            };
            _center.normal.textColor = DimColor;

            _huge = new GUIStyle(GUI.skin.label)
            {
                fontSize = 54,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperCenter
            };

            _stylesReady = true;
        }

        private static string StageLabel(DrunkMeter.Stage stage)
        {
            switch (stage)
            {
                case DrunkMeter.Stage.Sober: return "SOBER";
                case DrunkMeter.Stage.Tipsy: return "TIPSY";
                case DrunkMeter.Stage.Drunk: return "DRUNK";
                default: return "BLACKOUT";
            }
        }

        private static void DrawRect(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private static void DrawBar(Rect rect, float value, Color fill, Color background)
        {
            DrawRect(rect, background);
            DrawRect(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(value), rect.height), fill);
        }
    }
}
