// T-Q10: DialogStepDto + DialogOptionDto — server → client payload для active dialog step.
// Pattern: ContractDto/ContractResultDto (Trade). Lightweight, INetworkSerializable.

using Unity.Netcode;

namespace ProjectC.Quests.Dto
{
    public struct DialogStepDto : INetworkSerializable
    {
        public string treeId;
        public string nodeId;
        public string speakerNpcId;        // ref into QuestDatabase.npcs (для UI: portrait)
        public string speakerDisplayName;  // S10: display name резолвится на сервере (UI не делает lookup)
        public string speakerText;         // localized text (T-Q10: plain string, T-Q18: localization key)
        public DialogOptionDto[] options; // empty = dialog end
        public bool isEnd;              // true → close dialog window
        public bool hasMerchant;        // T-MERCH01: true если у NPC активен правый блок магазина
        public bool hasBlacksmith;      // T-SMITH01: true если у NPC активен блок кузницы
        // T-DCN01 P2: серверный контекст собеседника (фракция/реп/отношение/квесты) — клиентский
        // каталог QuestDatabase на чистом клиенте недоступен, поэтому контекст едет в каждом шаге.
        public bool hasContext;
        public NpcDialogContextDto context;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            // T-Q11c-fix: struct value semantics — local var для serialize, обратно в поля на READ.
            var tree = treeId;
            var node = nodeId;
            var npc = speakerNpcId;
            var npcName = speakerDisplayName;
            var text = speakerText;
            if (s.IsWriter) { tree = treeId ?? ""; node = nodeId ?? ""; npc = speakerNpcId ?? ""; npcName = speakerDisplayName ?? ""; text = speakerText ?? ""; }
            s.SerializeValue(ref tree);
            s.SerializeValue(ref node);
            s.SerializeValue(ref npc);
            s.SerializeValue(ref npcName);
            s.SerializeValue(ref text);
            if (s.IsReader) { treeId = tree ?? ""; nodeId = node ?? ""; speakerNpcId = npc ?? ""; speakerDisplayName = npcName ?? ""; speakerText = text ?? ""; }
            s.SerializeValue(ref isEnd);
            s.SerializeValue(ref hasMerchant);
            s.SerializeValue(ref hasBlacksmith);
            // T-DCN01 P2: контекст всегда сериализуем (пустой struct при hasContext=false —
            // writer/reader пустая строка, чтобы не ломать позиционную схему).
            s.SerializeValue(ref hasContext);
            var ctx = context; // T-DCN01 P5: тот же local-var паттерн, что у полей выше (struct semantics)
            ctx.NetworkSerialize(s);
            if (s.IsReader) context = ctx;
            SerializeOptions(ref options, s);
        }

        private static void SerializeOptions<T>(ref DialogOptionDto[] arr, BufferSerializer<T> s) where T : IReaderWriter
        {
            int len = arr?.Length ?? 0;
            s.SerializeValue(ref len);
            if (s.IsReader) arr = len > 0 ? new DialogOptionDto[len] : null;
            for (int i = 0; i < len; i++)
            {
                var item = arr != null && i < arr.Length ? arr[i] : default;
                item.NetworkSerialize(s);
                if (arr != null) arr[i] = item;
            }
        }
    }

    public struct DialogOptionDto : INetworkSerializable
    {
        public int index;             // server-side option index
        public string label;          // button text
        public bool available;        // false = grayed (conditions not met)
        public string unavailableReason; // short RU hint (e.g. "Нужен ключ")

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            // T-Q11c-fix: в struct ref-поля readonly в serialization, поэтому пишем через
            // local var. На READ side: после SerializeValue local var содержит значение,
            // но this.* НЕ обновляется (struct value semantics). Присваиваем обратно.
            var lbl = label;
            var reason = unavailableReason;
            if (s.IsWriter) { lbl = label ?? ""; reason = unavailableReason ?? ""; }
            s.SerializeValue(ref lbl);
            s.SerializeValue(ref reason);
            // Read: сохраняем прочитанное обратно в struct fields
            if (s.IsReader) { label = lbl ?? ""; unavailableReason = reason ?? ""; }
            s.SerializeValue(ref index);
            s.SerializeValue(ref available);
        }
    }

    public struct DialogActionResultDto : INetworkSerializable
    {
        public byte actionType;     // DialogueActionType enum
        public bool success;
        public string errorMessage;
        public string resultData;   // optional (e.g. questId offered, "npcId:value" for AddNpcAttitude)
        public int intParam;        // T-Q25: delta value для GiveCredits/AddReputation/AddNpcAttitude

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            // T-Q11c-fix: struct value semantics — local var для serialize, обратно в поля на READ.
            var err = errorMessage;
            var dat = resultData;
            if (s.IsWriter) { err = errorMessage ?? ""; dat = resultData ?? ""; }
            s.SerializeValue(ref err);
            s.SerializeValue(ref dat);
            if (s.IsReader) { errorMessage = err ?? ""; resultData = dat ?? ""; }
            s.SerializeValue(ref actionType);
            s.SerializeValue(ref success);
            s.SerializeValue(ref intParam);
        }
    }

    // T-DCN01 P2: контекст собеседника для шага диалога. Собирается сервером (QuestServer.BuildNpcDialogContext):
    // клиент не имеет QuestDatabase-каталога на удалённой сессии, поэтому имена и награды резолвятся здесь.
    // Цвет/тир фракции клиент берёт из FactionCatalog по factionWireId (Resources — доступен клиенту).
    public struct NpcDialogContextDto : INetworkSerializable
    {
        public string npcId;               // базовый id NPC (не рантайм-id толпы)
        public string displayName;         // локализованное на сервере имя
        public int factionWireId;          // 0 = без фракции
        public string factionDisplayName;  // локализованное имя фракции ("" при wireId=0)
        public int factionReputation;      // репутация игрока во фракции NPC (-100..100)
        public int npcAttitude;            // личное отношение к NPC (кламп def.personalAttitudeMin/Max)
        public bool hasMerchant;
        public bool hasBlacksmith;
        public NpcDialogQuestDto[] quests; // offer/turnIn квесты этого NPC (может быть пусто)

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            var npc = npcId;
            var name = displayName;
            var facName = factionDisplayName;
            if (s.IsWriter) { npc = npcId ?? ""; name = displayName ?? ""; facName = factionDisplayName ?? ""; }
            s.SerializeValue(ref npc);
            s.SerializeValue(ref name);
            s.SerializeValue(ref facName);
            if (s.IsReader) { npcId = npc ?? ""; displayName = name ?? ""; factionDisplayName = facName ?? ""; }
            s.SerializeValue(ref factionWireId);
            s.SerializeValue(ref factionReputation);
            s.SerializeValue(ref npcAttitude);
            s.SerializeValue(ref hasMerchant);
            s.SerializeValue(ref hasBlacksmith);
            SerializeQuests(ref quests, s);
        }

        private static void SerializeQuests<T>(ref NpcDialogQuestDto[] arr, BufferSerializer<T> s) where T : IReaderWriter
        {
            int len = arr?.Length ?? 0;
            s.SerializeValue(ref len);
            if (s.IsReader) arr = len > 0 ? new NpcDialogQuestDto[len] : null;
            for (int i = 0; i < len; i++)
            {
                var item = arr != null && i < arr.Length ? arr[i] : default;
                item.NetworkSerialize(s);
                if (arr != null) arr[i] = item;
            }
        }
    }

    // T-DCN01 P2: одна строка квеста NPC в контексте диалога.
    // state: QuestState byte (0 Discovered … 5 TurnedIn); 255 = квеста нет в журнале игрока.
    // lockedReason: человекочитаемая причина из QuestWorld.ArePrerequisitesMet (пусто — доступно или уже в журнале).
    // rewardsSummary: строка наград, собранная на сервере (только то, что реально выдаётся в TryTurnIn).
    public struct NpcDialogQuestDto : INetworkSerializable
    {
        public string questId;
        public string displayName;
        public string description;
        public byte state;
        public bool offersHere;   // NPC выдаёт квест (GetQuestOfferIds)
        public bool turnsInHere;  // NPC принимает квест (GetQuestTurnInIds)
        public string lockedReason;
        public string rewardsSummary;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            var qid = questId;
            var name = displayName;
            var desc = description;
            var reason = lockedReason;
            var rewards = rewardsSummary;
            if (s.IsWriter)
            {
                qid = questId ?? ""; name = displayName ?? ""; desc = description ?? "";
                reason = lockedReason ?? ""; rewards = rewardsSummary ?? "";
            }
            s.SerializeValue(ref qid);
            s.SerializeValue(ref name);
            s.SerializeValue(ref desc);
            s.SerializeValue(ref reason);
            s.SerializeValue(ref rewards);
            if (s.IsReader)
            {
                questId = qid ?? ""; displayName = name ?? ""; description = desc ?? "";
                lockedReason = reason ?? ""; rewardsSummary = rewards ?? "";
            }
            s.SerializeValue(ref state);
            s.SerializeValue(ref offersHere);
            s.SerializeValue(ref turnsInHere);
        }
    }
}
