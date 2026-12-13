// Cloudy Navigator — секция «Диалог» (T-DCN01 P4): контекст последнего собеседника.
// Данные — серверный NpcDialogContextDto из шага диалога (QuestClientState.LastDialogContext,
// хранит контекст после закрытия окна) + живые проекции CnDataFeed (квесты игрока).
// Сам разговор остаётся окном DialogWindow: отсюда — честный диплинк «Говорить»
// (ClosePanel сначала, как OpenCraftingStation в T-CN01) и переходы в Журнал/Атлас связей.
// Игровые вызовы — только через CnActions (AcceptQuest/ToggleQuest) и RequestTalkToNpc ниже.
using System;
using System.Collections.Generic;
using ProjectC.Quests;
using ProjectC.Quests.Client;
using ProjectC.Quests.Dto;
using ProjectC.Quests.UI;
using ProjectC.Reputation;
using ProjectCCloudyNavigator.Actions;
using ProjectCCloudyNavigator.Data;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Собеседник и его контекст: фракция, репутация, отношение, квесты, переходы.</summary>
    public sealed class CnDialogPanel
    {
        private readonly CnActions _actions;
        private readonly Action<CnActionResult> _onResult;
        private readonly CnTip _tip;
        private readonly CnMotion _motion;
        private readonly Action<string> _openQuestJournal;
        private readonly Action _openRel;

        private readonly VisualElement _root;
        private readonly VisualElement _body;
        private CnDataFeed _feed;
        private string _signature = string.Empty;
        private string _focusNpcId = string.Empty;

        public CnDialogPanel(CnActions actions, Action<CnActionResult> onResult, CnTip tip, CnMotion motion,
            Action<string> openQuestJournal, Action openRel)
        {
            _actions = actions;
            _onResult = onResult;
            _tip = tip;
            _motion = motion;
            _openQuestJournal = openQuestJournal;
            _openRel = openRel;

            _root = CnStyle.Box("cn-dialog"); // T-UI22 S3: grow/shrink — USS (.cn-dialog), не инлайн

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.style.flexGrow = 1;
            scroll.style.flexShrink = 1;
            _body = CnStyle.Box("cn-dialog__body"); // flex-direction: column — USS
            scroll.Add(_body);
            _root.Add(scroll);
        }

        public VisualElement Build() => _root;

        /// <summary>Открыть с фокусом на NPC (диплинк из окна диалога; пусто — последний собеседник).</summary>
        public void Open(string focusNpcId)
        {
            _focusNpcId = focusNpcId ?? string.Empty;
            _signature = string.Empty;
        }

        public void Refresh(CnDataFeed feed)
        {
            _feed = feed;
            var ctx = ResolveContext(out bool liveConversation);
            string sig = BuildSignature(ctx, liveConversation);
            if (sig == _signature) return;
            _signature = sig;

            // T-UI22 S3: смена собеседника/шага — облачный Swap (паттерн CnQuestsPanel);
            // раньше _motion был мёртв (только присваивание в конструкторе).
            if (_motion != null && _root.layout.width > 1f)
            {
                _motion.Swap(_root, () => Rebuild(ctx, liveConversation));
                return;
            }

            Rebuild(ctx, liveConversation);
        }

        private static NpcDialogContextDto? ResolveContext(out bool liveConversation)
        {
            var dialog = DialogWindow.Instance;
            liveConversation = dialog != null && dialog.IsOpen;
            if (liveConversation)
            {
                var current = dialog.CurrentContext;
                if (current.HasValue) return current;
            }
            var state = QuestClientState.Instance;
            if (state != null && state.HasLastDialogContext) return state.LastDialogContext;
            return null;
        }

        private string BuildSignature(NpcDialogContextDto? ctx, bool liveConversation)
        {
            if (!ctx.HasValue) return "empty|" + _focusNpcId + "|" + liveConversation;
            var c = ctx.Value;
            var sb = new System.Text.StringBuilder();
            sb.Append(c.npcId).Append('|').Append(_focusNpcId).Append('|').Append(liveConversation);
            sb.Append('|').Append(ResolveLiveFactionReputation(c)).Append('|').Append(ResolveLiveAttitude(c));
            if (c.quests != null)
            {
                for (int i = 0; i < c.quests.Length; i++)
                {
                    var q = c.quests[i];
                    var row = FindFeedQuest(q.questId);
                    int st = row.HasValue ? row.Value.state : q.state;
                    sb.Append('|').Append(q.questId).Append(':').Append(st);
                    if (row.HasValue && row.Value.goals != null)
                        for (int j = 0; j < row.Value.goals.Length; j++)
                            sb.Append(',').Append(row.Value.goals[j].completed ? 1 : 0)
                              .Append('/').Append(row.Value.goals[j].currentValue);
                }
            }
            return sb.ToString();
        }

        private void Rebuild(NpcDialogContextDto? ctxNullable, bool liveConversation)
        {
            _body.Clear();
            if (!ctxNullable.HasValue)
            {
                _body.Add(HeadLabel("Нет собеседника"));
                _body.AddText(CnStyle.Muted, "Поговорите с кем-нибудь — подойдите и нажмите E, " +
                    "или свяжитесь по радио (T в кресле пилота). Здесь появятся его фракция, " +
                    "отношение и задания.");
                return;
            }

            var ctx = ctxNullable.Value;
            int rep = ResolveLiveFactionReputation(ctx);
            int att = ResolveLiveAttitude(ctx);
            var fDef = ctx.factionWireId > 0 ? ResolveFactionDef(ctx.factionWireId) : null;
            Color facColor = fDef != null ? fDef.color : new Color(0.5f, 0.5f, 0.5f);

            var headRow = CnStyle.Row(string.Empty);
            var nameLabel = HeadLabel(string.IsNullOrEmpty(ctx.displayName) ? ctx.npcId : ctx.displayName);
            nameLabel.AddToClassList("cn-dialog__head-name"); // T-UI22 S3: grow из USS, не инлайн
            headRow.Add(nameLabel);
            string npcId = ctx.npcId;
            string displayName = ctx.displayName;
            var talkBtn = CnStyle.Control("Говорить", string.Empty, () =>
            {
                var result = TalkToNpc(npcId, displayName);
                _onResult?.Invoke(result);
            });
            headRow.Add(talkBtn);
            _body.Add(headRow);

            _body.AddText(CnStyle.Dim, liveConversation ? "Разговор идёт прямо сейчас" : "Последний разговор");

            if (!string.IsNullOrEmpty(_focusNpcId) && _focusNpcId != ctx.npcId)
                _body.AddText(CnStyle.Warn, "Запрошен другой собеседник — показан последний разговор " +
                    "(контекст произвольного NPC клиент не знает без каталога на сервере).");

            // Фракция + репутация с фирменным цветом и полосой.
            var facRow = CnStyle.Row("cn-dialog__facrow");
            var dot = CnStyle.Box("cn-dialog__dot");
            dot.style.backgroundColor = facColor; // фирменный цвет фракции — единственный легитимный инлайн
            facRow.Add(dot);
            string facName = ctx.factionWireId > 0 && !string.IsNullOrEmpty(ctx.factionDisplayName)
                ? ctx.factionDisplayName : "Без фракции";
            facRow.Add(CnStyle.Label(facName, string.Empty));
            _body.Add(facRow);

            if (ctx.factionWireId > 0)
            {
                string tierName = null;
                try { tierName = fDef != null ? fDef.GetTier(rep)?.tier : null; } catch { tierName = null; }
                _body.AddText(CnStyle.Muted, "Репутация: " + rep +
                    (string.IsNullOrEmpty(tierName) ? string.Empty : " · " + tierName));
                var bg = CnStyle.Box("cn-dialog__repbar");
                var fill = CnStyle.Box("cn-dialog__repbar-fill");
                fill.style.width = new Length(Mathf.Clamp01((rep + 100f) / 200f) * 100f, LengthUnit.Percent);
                fill.style.backgroundColor = fDef != null ? facColor : CnStyle.Accent;
                bg.Add(fill);
                _body.Add(bg);
            }

            _body.AddText(CnStyle.Muted, "Отношение: " + (att > 0 ? "+" : string.Empty) + att);

            if (ctx.hasMerchant || ctx.hasBlacksmith)
            {
                var services = new List<string>();
                if (ctx.hasMerchant) services.Add("торговля");
                if (ctx.hasBlacksmith) services.Add("кузница");
                _body.AddText(CnStyle.Dim, "Услуги собеседника (" + string.Join(", ", services) +
                    ") — в окне диалога: нажмите «Говорить».");
            }

            // Квесты собеседника.
            _body.Add(Cap("Квесты собеседника"));
            if (ctx.quests == null || ctx.quests.Length == 0)
            {
                _body.AddText(CnStyle.Dim, "У этого собеседника нет заданий.");
            }
            else
            {
                for (int i = 0; i < ctx.quests.Length; i++)
                    _body.Add(QuestRow(ctx, ctx.quests[i]));
            }

            // Переходы к полным разделам.
            var navRow = CnStyle.Row("cn-dialog__navrow");
            var journalBtn = CnStyle.Control("ЖУРНАЛ", string.Empty, () => _openQuestJournal?.Invoke(null));
            journalBtn.style.marginRight = 8;
            navRow.Add(journalBtn);
            navRow.Add(CnStyle.Control("АТЛАС СВЯЗЕЙ", string.Empty, () => _openRel?.Invoke()));
            _body.Add(navRow);
        }

        private VisualElement QuestRow(NpcDialogContextDto ctx, NpcDialogQuestDto q)
        {
            var row = CnDataFeedQuestRow(q);
            int state = row.HasValue ? row.Value.state : q.state;
            bool locked = state == 255 && !string.IsNullOrEmpty(q.lockedReason);
            bool inJournal = row.HasValue;

            var box = CnStyle.Box("cn-dialog__quest");
            if (locked) box.AddToClassList("is-locked");

            string title = string.IsNullOrEmpty(q.displayName) ? q.questId : q.displayName;
            var titleLabel = CnStyle.Label(title, "cn-dialog__quest-title");
            box.Add(titleLabel);

            string role = q.offersHere && q.turnsInHere ? "Выдаёт и принимает"
                : q.offersHere ? "Выдаёт"
                : q.turnsInHere ? "Принимает" : string.Empty;
            string status = state switch
            {
                0 => "В журнале — не принят",
                1 => "Предложен",
                2 => "В работе",
                3 => q.turnsInHere ? "Готов к сдаче здесь" : "Выполнен",
                4 => "Провален",
                5 => "Сдан",
                _ => locked ? q.lockedReason : "Нет в журнале",
            };
            string roleStatus = string.IsNullOrEmpty(role) ? status : role + " · " + status;
            box.AddText(CnStyle.Ice, roleStatus, 12);

            if (!string.IsNullOrEmpty(q.description))
                box.AddText(CnStyle.Muted, q.description, 12);

            if (row.HasValue)
            {
                string goals = GoalsLine(row.Value);
                if (!string.IsNullOrEmpty(goals))
                    box.AddText(CnStyle.Dim, goals, 12);
            }

            if (!string.IsNullOrEmpty(q.rewardsSummary))
                box.AddText(CnStyle.Dim, "Награда: " + q.rewardsSummary, 12);

            // Hover-карточка в языке CN: роль/статус/награда, подпись — описание.
            if (_tip != null)
            {
                string capRole = role, capStatus = status, capRewards = q.rewardsSummary, capDesc = q.description;
                string capTitle = title;
                _tip.Hover(box, () => CnTipCard.Make(capTitle)
                    .Row("Роль", string.IsNullOrEmpty(capRole) ? "—" : capRole)
                    .Row("Статус", capStatus)
                    .Row("Награда", string.IsNullOrEmpty(capRewards) ? "—" : capRewards)
                    .Foot(string.IsNullOrEmpty(capDesc) ? "Сдача и награда — в диалоге у собеседника." : capDesc));
            }

            var btnRow = CnStyle.Row("cn-dialog__btnrow");
            string questId = q.questId;
            string questName = title;
            if (state == 0 && q.offersHere)
            {
                var acceptBtn = CnStyle.Control("ПРИНЯТЬ", string.Empty, () =>
                {
                    var result = _actions.AcceptQuest(questId, questName);
                    _onResult?.Invoke(result);
                    _signature = string.Empty; // сервер пришлёт снапшот — перестроимся на следующем тике
                });
                acceptBtn.style.marginRight = 8;
                btnRow.Add(acceptBtn);
            }
            if (inJournal)
            {
                var trackBtn = CnStyle.Control(row.Value.isTracked ? "СНЯТЬ С СЛЕЖКИ" : "СЛЕДИТЬ", string.Empty, () =>
                {
                    var result = _actions.ToggleQuest(questId, questName);
                    _onResult?.Invoke(result);
                    _signature = string.Empty;
                });
                trackBtn.style.marginRight = 8;
                btnRow.Add(trackBtn);
            }
            var journalBtn = CnStyle.Control("В ЖУРНАЛЕ", string.Empty, () => _openQuestJournal?.Invoke("q:" + questId));
            btnRow.Add(journalBtn);
            box.Add(btnRow);

            return box;
        }

        private CnQuestRow? CnDataFeedQuestRow(NpcDialogQuestDto q) => FindFeedQuest(q.questId);

        private CnQuestRow? FindFeedQuest(string questId)
        {
            if (_feed == null || _feed.quests == null || string.IsNullOrEmpty(questId)) return null;
            var quests = _feed.quests;
            for (int i = 0; i < quests.Length; i++)
                if (quests[i].questId == questId) return quests[i];
            return null;
        }

        private static string GoalsLine(CnQuestRow row)
        {
            if (row.goals == null || row.goals.Length == 0) return string.Empty;
            var parts = new List<string>();
            for (int i = 0; i < row.goals.Length; i++)
            {
                var g = row.goals[i];
                if (g.completed) continue;
                string desc = string.IsNullOrEmpty(g.description) ? "Цель" : g.description;
                parts.Add(desc + " " + g.currentValue + "/" + g.requiredQuantity);
            }
            if (parts.Count == 0) return "Все цели выполнены";
            return string.Join(" · ", parts);
        }

        /// <summary>
        /// Диплинк «Говорить» по образцу CnActions.OpenCraftingStation (T-CN01):
        /// честная проверка достижимости (пешком рядом или радио с капитаном), сначала ClosePanel CN,
        /// потом RequestTalkToNpc. Сервер перепроверит дистанцию авторитативно.
        /// </summary>
        // T-MCN01 P4: internal — секция «Рынок» зовёт тот же диплинк «Говорить» к последнему торговцу.
        internal static CnActionResult TalkToNpc(string baseNpcId, string displayName)
        {
            if (string.IsNullOrEmpty(baseNpcId))
                return CnActionResult.Fail("неизвестно, с кем говорить");

            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || nm.LocalClient?.PlayerObject == null)
                return CnActionResult.Fail("нет игровой сессии");

            var np = nm.LocalClient.PlayerObject.GetComponent<ProjectC.Player.NetworkPlayer>();
            if (np == null) return CnActionResult.Fail("локальный игрок не найден");

            var ctrl = FindControllerByBaseId(baseNpcId, np.GetEffectivePosition());
            if (ctrl == null)
                return CnActionResult.Fail("собеседник не заспавнен рядом — подойдите ближе или выйдите на радио");

            bool inRange;
            if (np.IsInShip && np.CurrentShip != null)
            {
                inRange = ProjectC.Docking.Client.ShipRadioScanner
                    .IsPlayerWithinShipRadioRangeOfNpc(np.CurrentShip, ctrl, baseNpcId);
            }
            else
            {
                inRange = ctrl.IsWithinDistance(np.GetEffectivePosition());
            }
            if (!inRange)
                return CnActionResult.Fail("далековато — подойдите ближе (E) или свяжитесь по радио (T в кресле пилота)");

            var ui = ProjectC.UI.UIManager.Instance;
            if (ui != null && ui.IsPanelOpen(CloudyNavigatorHost.PanelName))
                ui.ClosePanel(CloudyNavigatorHost.PanelName);

            np.RequestTalkToNpc(baseNpcId, null);
            return CnActionResult.Ok("разговор: " + displayName);
        }

        private static NpcController FindControllerByBaseId(string baseNpcId, Vector3 playerPos)
        {
            var direct = NpcController.Find(baseNpcId);
            if (direct != null) return direct;

            // Толпа PRIMUM: реестр ключуется рантайм-id тел, базовый id — у definition.
            NpcController[] all;
            try { all = UnityEngine.Object.FindObjectsByType<NpcController>(FindObjectsInactive.Exclude); }
            catch { return null; }
            NpcController best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < all.Length; i++)
            {
                var c = all[i];
                if (c == null || c.BaseNpcId != baseNpcId) continue;
                float d = Vector3.Distance(playerPos, c.transform.position);
                if (d < bestDist) { bestDist = d; best = c; }
            }
            return best;
        }

        private static int ResolveLiveFactionReputation(NpcDialogContextDto ctx)
        {
            int fallback = ctx.factionReputation;
            if (ctx.factionWireId <= 0 || ctx.factionWireId > 255) return fallback;
            var rep = ReputationClientState.Instance;
            if (rep == null || !rep.CurrentReputation.HasValue) return fallback;
            if (!rep.KnownFactionIds.Contains((byte)ctx.factionWireId)) return fallback;
            var entries = rep.CurrentReputation.Value.entries;
            if (entries == null) return fallback;
            for (int i = 0; i < entries.Length; i++)
                if (entries[i].faction == (byte)ctx.factionWireId) return entries[i].value;
            return fallback;
        }

        private static int ResolveLiveAttitude(NpcDialogContextDto ctx)
        {
            var att = NpcAttitudeClientState.Instance;
            if (att == null || string.IsNullOrEmpty(ctx.npcId)) return ctx.npcAttitude;
            if (!att.KnownNpcIds.Contains(ctx.npcId)) return ctx.npcAttitude;
            return att.GetAttitudeForNpc(ctx.npcId);
        }

        private static ProjectC.Factions.FactionDefinition ResolveFactionDef(int wireId)
        {
            try
            {
                var cat = ProjectC.Knowledge.FactionCatalog.Instance ?? new ProjectC.Knowledge.FactionCatalog();
                return cat != null ? cat.GetByWireId(wireId) : null;
            }
            catch { return null; }
        }

        private Label HeadLabel(string text)
        {
            // T-UI22 S3: типографика — USS (.cn-dialog__head), не инлайн.
            return CnStyle.Label(text, "cn-dialog__head");
        }

        private VisualElement Cap(string text)
        {
            return CnStyle.Cap(text, "cn-dialog__cap");
        }
    }

    /// <summary>Мелкие текстовые хелперы панели в языке CnStyle (T-UI22 S3: база — USS-класс, цвет/кегль — параметр).</summary>
    internal static class CnDialogPanelTextExtensions
    {
        public static void AddText(this VisualElement parent, Color color, string text, float fontSize = 13)
        {
            var label = CnStyle.Label(text, "cn-dialog__text");
            label.style.color = color;
            label.style.fontSize = fontSize;
            parent.Add(label);
        }
    }
}
