// T-SMITH20: editor-only generator for 20 named PRIMUM blacksmiths.
// Creates NpcDefinition + NpcMerchantTable + NpcBlacksmithConfig + DialogTree assets,
// named tier product clones, registers everything in QuestDatabase, places instances
// of the canonical [Mira] prefab under WorldScene_0_0/NPC_PRIMUM_BLACKSMITHS near Mira,
// and bakes the Floating Origin catalog.
// Run through Aura execute_script: Preview / CreateAssets / PlaceInScene / BakeFo /
// ApplyFactionsAndModels / VerifyAll.

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using ProjectC.Items;
using ProjectC.Equipment;
using ProjectC.Factions;
using ProjectC.AI;
using ProjectC.Quests;
using ProjectC.Dialogue;
using ProjectC.World.FloatingOrigin.Network;
using ProjectC.EditorTools.FloatingOrigin;

namespace ProjectC.EditorTools.Blacksmiths
{
    public static class BlacksmithPrimumn20Generator
    {
        private const string PrefabPath = "Assets/_Project/Prefabs/NPC/[Mira] - DON`T DELETE DEFOULT.prefab";
        private const string WorldPath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        private const string DatabasePath = "Assets/_Project/Quests/Data/QuestDatabase.asset";
        private const string DefDir = "Assets/_Project/Quests/Data/Npcs/Blacksmiths";
        private const string TableDir = "Assets/_Project/Quests/Data/Merchants/Blacksmiths";
        private const string TreeDir = "Assets/_Project/Quests/Data/Dialogs/Blacksmiths";
        private const string ConfigDir = "Assets/_Project/Quests/Data/Blacksmiths";
        private const string ItemDir = "Assets/_Project/Resources/Equipment/Blacksmith";
        private const string ArmorDir = "Assets/_Project/Resources/Equipment/Clothing/Armor";
        private const string WeaponDir = "Assets/_Project/Resources/Equipment/Weapons";
        private const string GroupObjectName = "NPC_PRIMUM_BLACKSMITHS";
        private const string CatalogPath = "Assets/_Project/Prefabs/FloatingOrigin/GlobalMotionPilotSceneCatalog.asset";
        private const string ProfilePath = "Assets/_Project/Prefabs/FloatingOrigin/GlobalMotionPilotProfile.asset";
        private const string NavMeshPath = "Assets/_Project/Scenes/World/WorldScene_0_0/NavMesh-WorldRoot_0_0.asset";
        private const string NpcAnimatorPath = "Assets/_Project/Animation/AI/NpcAnimator_Goblin.overrideController";

        private const string GuildThoughtsPath = "Assets/_Project/Resources/Data/Factions/GuildOfThoughts.asset";
        private const string GuildCreationPath = "Assets/_Project/Resources/Data/Factions/GuildOfCreation.asset";
        private const string FreeTradersPath = "Assets/_Project/Resources/Data/Factions/FreeTraders.asset";

        private const string BronzeMaterialPath = ItemDir + "/Forge_Material_Bronze_Ingot.asset";
        private const string SteelMaterialPath = ItemDir + "/Forge_Material_Steel_Ingot.asset";
        private const string CompositeMaterialPath = ItemDir + "/Forge_Material_Composite_Ingot.asset";
        private const string BronzeIngotBase = "Assets/_Project/Resources/Items/Item_Resources_Медный_слиток.asset";
        private const string SteelIngotBase = "Assets/_Project/Resources/Items/Item_Resources_Железный_слиток.asset";
        private const string CompositeIngotBase = "Assets/_Project/Resources/Items/Item_Food_Technical_Carbon_Fiber.asset";
        private const string AntigravResourcePath = "Assets/_Project/Resources/Items/Item_Antigrav_Raw_Antigrav.asset";

        private sealed class SmithSpec
        {
            public readonly string TierKey;
            public readonly string FactionKey;
            public readonly string First;
            public readonly string Last;
            public readonly string ModelCategory;
            public readonly string ModelName;
            public readonly string Greeting;
            public readonly string Browse;
            public readonly string Haggle;
            public readonly string Forge;
            public readonly string Hook;
            public readonly string HookAccept;
            public readonly string SignatureName;
            public readonly string SignatureBasePath;
            public readonly bool SignatureIsWeapon;
            public readonly int SignatureBonus;

            public SmithSpec(
                string tierKey, string factionKey, string first, string last,
                string modelCategory, string modelName,
                string greeting, string browse, string haggle, string forge,
                string hook, string hookAccept,
                string signatureName, string signatureBasePath, bool signatureIsWeapon, int signatureBonus)
            {
                TierKey = tierKey; FactionKey = factionKey; First = first; Last = last;
                ModelCategory = modelCategory; ModelName = modelName;
                Greeting = greeting; Browse = browse; Haggle = haggle; Forge = forge;
                Hook = hook; HookAccept = hookAccept;
                SignatureName = signatureName; SignatureBasePath = signatureBasePath;
                SignatureIsWeapon = signatureIsWeapon; SignatureBonus = signatureBonus;
            }

            public string FullName { get { return First + " " + Last; } }
        }

        private sealed class TierMeta
        {
            public readonly string Key;
            public readonly string Number;
            public readonly string Code;
            public readonly string Title;
            public readonly string AdjM;
            public readonly string AdjF;
            public readonly string AdjPl;
            public readonly BlacksmithTierMask Mask;
            public readonly BlacksmithUpgradeTier UpTier;
            public readonly string MaterialPath;
            public readonly string ResourcePath;
            public readonly float SaleMultiplier;
            public readonly string[] WeaponFiles;

            public TierMeta(string key, string number, string code, string title,
                string adjM, string adjF, string adjPl, BlacksmithTierMask mask,
                BlacksmithUpgradeTier upTier, string materialPath, string resourcePath,
                float saleMultiplier, string[] weaponFiles)
            {
                Key = key; Number = number; Code = code; Title = title;
                AdjM = adjM; AdjF = adjF; AdjPl = adjPl; Mask = mask; UpTier = upTier;
                MaterialPath = materialPath; ResourcePath = resourcePath;
                SaleMultiplier = saleMultiplier; WeaponFiles = weaponFiles;
            }
        }

        private static readonly string[] ArmorParts = { "CHEST", "HEAD", "LEGS", "FEET", "SHOULDERS", "BELT", "BACK" };
        private static readonly string[] ArmorPartNamesM = { "нагрудник", "шлем", "", "", "", "пояс", "" };
        private static readonly string[] ArmorPartNamesF = { "", "", "", "", "", "", "наспинная пластина" };
        private static readonly string[] ArmorPartNamesPl = { "", "", "поножи", "сапоги", "наплечники", "", "" };

        private static readonly Dictionary<string, TierMeta> Tiers = BuildTiers();

        private static Dictionary<string, TierMeta> BuildTiers()
        {
            var map = new Dictionary<string, TierMeta>();
            map["bronze"] = new TierMeta(
                "bronze", "03", "BRONZE", "Бронза", "Бронзовый", "Бронзовая", "Бронзовые",
                BlacksmithTierMask.Bronze, BlacksmithUpgradeTier.Bronze,
                BronzeMaterialPath, BronzeMaterialPath, 3.0f, new[]
                {
                    "AXE_03_BRONZE", "BOW_03_BRONZE", "CANE_03_BRONZE", "GSWORD_03_BRONZE",
                    "KNIFE_03_BRONZE", "PISTOL_03_BRONZE", "RAPIER_03_BRONZE", "SWORD_03_BRONZE"
                });
            map["steel"] = new TierMeta(
                "steel", "01", "STEEL", "Сталь", "Стальной", "Стальная", "Стальные",
                BlacksmithTierMask.Steel, BlacksmithUpgradeTier.Steel,
                SteelMaterialPath, SteelMaterialPath, 3.0f, new[]
                {
                    "AXE_01_STEEL", "BOW_01_STEEL", "CANE_01_STEEL", "GSWORD_01_STEEL",
                    "KNIFE_01_STEEL", "PISTOL_01_STEEL", "RAPIER_01_STEEL", "SWORD_01_STEEL", "XBOW_01_STEEL"
                });
            map["composite"] = new TierMeta(
                "composite", "02", "COMPOSITE", "Композит", "Композитный", "Композитная", "Композитные",
                BlacksmithTierMask.Composite, BlacksmithUpgradeTier.Composite,
                CompositeMaterialPath, CompositeMaterialPath, 3.0f, new[]
                {
                    "AXE_02_COMPOSITE", "BOW_02_COMPOSITE", "CANE_02_COMPOSITE", "GSWORD_02_COMPOSITE",
                    "KNIFE_02_COMPOSITE", "PISTOL_02_COMPOSITE", "RAPIER_02_COMPOSITE", "SWORD_02_COMPOSITE"
                });
            map["antigrav"] = new TierMeta(
                "antigrav", "04", "AGRAV", "Антигравий", "Антигравиевый", "Антигравиевая", "Антигравиевые",
                BlacksmithTierMask.Antigrav, BlacksmithUpgradeTier.Antigrav,
                null, AntigravResourcePath, 4.5f, new[]
                {
                    "AXE_04_AGRAV", "BOW_04_AGRAV", "CANE_04_AGRAV", "GSWORD_04_AGRAV",
                    "KNIFE_04_AGRAV", "PISTOL_04_AGRAV", "RAPIER_04_AGRAV", "SWORD_04_AGRAV"
                });
            return map;
        }

        // ── 20 named blacksmiths: tier, faction, gender-matched model, personal lines ──
        private static readonly SmithSpec[] Specs = new SmithSpec[]
        {
            new SmithSpec("steel", "thoughts", "Вернер", "Ким",
                "Archetypes", "PC_Char_HeavyArmour_Male_APOSE_v02",
                "Сталь любит терпение. Скажи, что нужно, — и не мешай молоту.",
                "Клинки и пластины из одной партии. Каждая прошла закалку трижды.",
                "Дешевле только сырой металл. За работу я беру как за работу.",
                "Работаю со сталью. Бронзу не варю, композит не клею — только сталь, зато до последнего слоя.",
                "Ищу человека, кто принесёт мне обломок старого шлюза. В нём сталь такой пробы, какой теперь не льют.",
                "Принесёшь — заплачу не кредитами, а клинком. Слово Кима.",
                "Клеймо Кима: стальной клинок", WeaponDir + "/Weapon_SWORD_01_STEEL.asset", true, 3),

            new SmithSpec("bronze", "thoughts", "Айгуль", "Сафина",
                "Archetypes", "PC_Char_Blacksmith_Female_APOSE_v02",
                "Бронза — металл разговоров. Она мягче стали и помнит руки мастера.",
                "Шлемы, поножи, наплечники. Всё литое, не клёпаное.",
                "Не торопись. Хорошая бронза не бывает дешёвой, зато не ржавеет от дождя.",
                "Только бронза. Медь, олово и немного секрета — вот и вся моя таблица.",
                "На фермах под городом есть старая бронзовая чаша. Мне нужен её край — на пробу.",
                "Принеси край, я отолью тебе шлем по мерке. Имя в нём будет твоё.",
                "Шлем Сафиной с бронзовой насечкой", ArmorDir + "/Clothing_ARM_03_BRONZE_HEAD.asset", false, 4),

            new SmithSpec("composite", "thoughts", "Тэо", "Морено",
                "Archetypes", "PC_Char_Scavenger_Male_APOSE_v01",
                "Композит не прощает спешки. Зато потом не весит ничего.",
                "Пластины, накладки, луки. Лёгкие — потому что небо не любит тяжесть.",
                "Каждый слой здесь стоит денег. Могу снять один — но тогда треснет.",
                "Работаю с композитом. Углеволокно, смолы, пресс. Сталь и бронза — не моя история.",
                "В трюме старого грузовика остался рулон углеволокна. Никто не хочет лезть — а мне он нужен.",
                "Достанешь рулон — сделаю тебе лук, который не слышно на ветру.",
                "Лук Морено «Тихий выстрел»", WeaponDir + "/Weapon_BOW_02_COMPOSITE.asset", true, 2),

            new SmithSpec("steel", "thoughts", "Юки", "Окада",
                "Archetypes", "PC_Char_Blacksmith_Female_APOSE_v02",
                "Сталь должна петь. Если клинок молчит — это не клинок, а полоса.",
                "Рапиры, ножи, наконечники. Всё точёное, всё проверено на срез.",
                "Торгуюсь редко. Цена — это честность мастера.",
                "Только сталь. Я не беру чужой металл в свою печь.",
                "Мне нужен старый напильник из мастерской гильдии. В нём сталь, которой я не видела двадцать лет.",
                "Найдёшь — получишь рапиру, что держит удар без заточки.",
                "Рапира Окады «Ласточка»", WeaponDir + "/Weapon_RAPIER_01_STEEL.asset", true, 2),

            new SmithSpec("bronze", "thoughts", "Малик", "Асланов",
                "Archetypes", "PC_Char_Blacksmith_Male_APOSE_v02",
                "Бронза — металл предков. С ней работали, когда небо было ниже.",
                "Топоры, ножи, клёпки. Простое, но на века.",
                "Не люблю торг. Скажи свою цену — я скажу свою. Сойдёмся или нет.",
                "Моя таблица — бронза. Медь и олово. Сталь оставь тем, кто гонится за блеском.",
                "В старой кузне на южной аллее осталась бронзовая наковальня. Мне бы её край.",
                "Принеси кусок — отолью топор, которому позавидуют и стальные.",
                "Топор Асланова «Горный зуб»", WeaponDir + "/Weapon_AXE_03_BRONZE.asset", true, 3),

            new SmithSpec("composite", "thoughts", "Богдана", "Верес",
                "Archetypes", "PC_Char_Blacksmith_Female_APOSE_v02",
                "Композит собирают слоями. Как характер — терпением.",
                "Шлемы и наплечники. Под дождём не ржавеют, под пулей трескаются, но держат.",
                "Скину, если возьмёшь комплект. По одной пластине — только цена мастера.",
                "Только композит. Печь у меня для смолы, не для стали.",
                "Нужен образец старой композитной обшивки с корабля «Странник». Хоть палец размером.",
                "Образец будет — шлем будет. И не спрашивай, зачем.",
                "Шлем Верес «Стеклянный купол»", ArmorDir + "/Clothing_ARM_02_COMPOSITE_HEAD.asset", false, 5),

            new SmithSpec("steel", "thoughts", "Ратмир", "Ильин",
                "Archetypes", "PC_Char_Blacksmith_Male_APOSE_v02",
                "Молот не спрашивает, кто перед ним. Он просто делает работу.",
                "Секиры, тесаки, гвозди. Всё тяжёлое, всё настоящее.",
                "Скидка — только за опт. Один клинок кормит меня один день.",
                "Сталь. Больше ничего. И не проси сэкономить на закалке.",
                "Надо вытащить стальную балку из рухнувшего моста. Одному не сдюжить.",
                "Притащишь — будет тебе секира с моим клеймом. Второй такой нет.",
                "Секира Ильина «Кузнечный гром»", WeaponDir + "/Weapon_AXE_01_STEEL.asset", true, 4),

            new SmithSpec("bronze", "thoughts", "Нурлан", "Бекетов",
                "City", "PC_Char_City_LowerCraftsman_APOSE_v02",
                "Бронза звенит честно. Подойди, послушай.",
                "Кинжалы, пряжки, наконечники. Всё литое в песок.",
                "Могу уступить за быстрый расчёт. Ждать не люблю.",
                "Только бронза. Степь не даёт нам стали, зато меди хватает.",
                "Караванщики бросили бронзовый ящик у восточных ворот. Мне нужен его замок.",
                "Достанешь замок — отолью кинжал, что режет верёвку с одного движения.",
                "Кинжал Бекетова «Степная игла»", WeaponDir + "/Weapon_KNIFE_03_BRONZE.asset", true, 3),

            new SmithSpec("composite", "thoughts", "Сабина", "Лоу",
                "Archetypes", "PC_Char_Blacksmith_Female_APOSE_v02",
                "Композит — это не металл. Это обещание, что вещь выдержит.",
                "Клинки из слоёв. Лёгкие, быстрые, злые.",
                "Не путай дешевизну с лёгкостью. Это разные вещи.",
                "Работаю только с композитом. Сталь для меня — прошлый век.",
                "Мне нужен целый лист композита с обшивки «Альбатроса». Не кусок — лист.",
                "Принесёшь — сделаю клинок, который ты даже не почувствуешь в руке.",
                "Клинок Лоу «Кромка ветра»", WeaponDir + "/Weapon_SWORD_02_COMPOSITE.asset", true, 3),

            new SmithSpec("steel", "creation", "Каспар", "фон Рейн",
                "Archetypes", "PC_Char_HeavyArmour_Male_APOSE_v02",
                "Гильдия Созидания не терпит халтуры. И я тоже.",
                "Двуручники и пластины. Для тех, кто идёт первым.",
                "Цена — фиксированная. Скидки — для тех, кто доказал пользу.",
                "Сталь. Моя печь знает только её.",
                "Нужен образец стали из корпуса «Цитадели». Гильдия заплатит, если принесёшь.",
                "Образец — и я выкую тебе двуручник, который не сломается о борт.",
                "Палаш фон Рейна «Зимний суд»", WeaponDir + "/Weapon_GSWORD_01_STEEL.asset", true, 5),

            new SmithSpec("bronze", "thoughts", "Мирра", "Такэда",
                "Archetypes", "PC_Char_Blacksmith_Female_APOSE_v02",
                "Бронза не любит крика. Говори тише — и она ответит.",
                "Трости, ножи, украшения. Всё с балансом, всё с весом.",
                "Уступить могу. Но не в ущерб работе.",
                "Только бронза. Медь, олово, немного лака.",
                "В храме на верхней террасе есть бронзовый колокол. Мне нужен осколок его языка.",
                "Принеси — сделаю трость, что звенит, как тот колокол.",
                "Трость-клинок Такэды «Бамбук»", WeaponDir + "/Weapon_CANE_03_BRONZE.asset", true, 2),

            new SmithSpec("composite", "thoughts", "Арон", "Шах",
                "Archetypes", "PC_Char_Scavenger_Male_APOSE_v01",
                "Композит любит точность. Промахнёшься с углом — выбросишь заготовку.",
                "Пистоли, приклады, накладки. Лёгкие и злые.",
                "Торг — это уважение. Но ниже себестоимости я не пойду.",
                "Только композит. Слои, смола, пресс — и никакой стали.",
                "Мне нужен композитный приклад от старого каравана. С меткой Шаха — моего деда.",
                "Найдёшь — соберу тебе пистоль, что не даст осечки в песчаную бурю.",
                "Пистоль Шаха «Караван»", WeaponDir + "/Weapon_PISTOL_02_COMPOSITE.asset", true, 3),

            new SmithSpec("steel", "creation", "Инес", "Гальярдо",
                "Archetypes", "PC_Char_HeavyArmour_Female_APOSE_v02",
                "Сталь на корабле — это жизнь. Я делаю её длиннее.",
                "Пистоли, ножи, пластины. Всё для тех, кто ходит по палубе.",
                "Скину за комплект. По отдельности — только за полную цену.",
                "Сталь. Гильдия Созидания дала мне печь, а я дала ей имя.",
                "С «Лорейн» сняли старый штурвал. Мне нужен его обод — на переплавку.",
                "Обод — и у тебя будет пистоль, что пробьёт стальную обшивку.",
                "Пистоль Гальярдо «Последний довод»", WeaponDir + "/Weapon_PISTOL_01_STEEL.asset", true, 3),

            new SmithSpec("steel", "creation", "Дэвид", "Чен",
                "Archetypes", "PC_Char_SteamExo_Male_APOSE_v01",
                "Пар и сталь — вот моя вера. Остальное — украшения.",
                "Тесаки, ножи, заклёпки. Всё под пар и тяжёлую руку.",
                "Торгуюсь только за партии. Один нож — одна цена.",
                "Только сталь. Моя мастерская работает на пару, не на угле.",
                "Нужен стальной поршень от старого экзоскелета. Целый, не треснутый.",
                "Поршень будет — тесак будет. С паром в обухе, как я люблю.",
                "Тесак Чена «Морской узел»", WeaponDir + "/Weapon_KNIFE_01_STEEL.asset", true, 3),

            new SmithSpec("composite", "thoughts", "Лейла", "Хаддад",
                "Archetypes", "PC_Char_Stylized_Engineer_Female_Hazard_APOSE_v01",
                "Композит — это будущее, которое уже наступило. Просто не все заметили.",
                "Нагрудники и наплечники. Держат удар и не тянут вниз.",
                "Цена честная. Я не торгую воздухом.",
                "Только композит. Смолы и волокно — моя таблица.",
                "На «Ветровороте» есть композитная плита с трещиной. Мне нужна трещина, а не плита.",
                "Принесёшь — сделаю нагрудник, что выдержит падение с палубы.",
                "Нагрудник Хаддад «Песчаная стена»", ArmorDir + "/Clothing_ARM_02_COMPOSITE_CHEST.asset", false, 6),

            new SmithSpec("bronze", "creation", "Стефан", "Ковач",
                "Archetypes", "PC_Char_SteamExo_Male_APOSE_v01",
                "Бронза — металл, который прощает новичка. Меня она уже не прощает.",
                "Нагрудники, пояса, сапоги. Крепко и без лишнего.",
                "Уступлю за опт. За одну вещь — не обижайся.",
                "Только бронза. Сталь — для тех, у кого есть уголёк.",
                "В старом литейном цехе осталась бронзовая форма. Мне нужна она, не металл.",
                "Форма — и я отолью тебе нагрудник по твоему размеру.",
                "Нагрудник Ковача «Молот и горн»", ArmorDir + "/Clothing_ARM_03_BRONZE_CHEST.asset", false, 5),

            new SmithSpec("steel", "free", "Ана", "Родригес",
                "Archetypes", "PC_Char_HeavyArmour_Female_APOSE_v02",
                "Свободный торговец никому не кланяется. Даже стали.",
                "Шлемы и клинки. Цена — как договоримся, но сталь — как надо.",
                "Люблю торг. Начнём с того, что ты скажешь честно.",
                "Только сталь. Гильдии мне не указ, печь своя.",
                "Друг мой, у меня украли стальной шлем. Не вернуть — так хоть голову тому, кто взял.",
                "Поможешь — сделаю тебе шлем, что не снимет ни один удар.",
                "Шлем Родригес «Железная роза»", ArmorDir + "/Clothing_ARM_01_STEEL_HEAD.asset", false, 4),

            new SmithSpec("antigrav", "creation", "Ильдар", "Юсупов",
                "Archetypes", "PC_Char_Stylized_Engineer_Male_Hazard_APOSE_v01",
                "Антигравий не куют. Его уговаривают. И платят за это очень много.",
                "Рапиры и пластины с антигравиевым слоем. Лёгкие, как ложь.",
                "Не торгуюсь. Материал редкий, работа долгая, цена окончательная.",
                "Только антигравий. Двадцать лет учусь — и всё ещё не до конца понимаю.",
                "Мне нужен обломок антигравиевого сердечника с «Шмеля». За него я отдам долг.",
                "Принесёшь сердечник — сделаю рапиру, что не имеет веса в руке.",
                "Рапира Юсупова «Невесомость»", WeaponDir + "/Weapon_RAPIER_04_AGRAV.asset", true, 6),

            new SmithSpec("bronze", "thoughts", "Марыся", "Коваль",
                "Archetypes", "PC_Char_Blacksmith_Female_APOSE_v02",
                "Бронза пахнет домом. Заходи, не стой на пороге.",
                "Ножи, сапоги, пряжки. Всё для того, чтобы дожить до весны.",
                "Скину, если возьмёшь две вещи. Одну — за полную цену.",
                "Только бронза. Медь и олово, и руки, которые помнят.",
                "У меня украли бронзовые сапоги. Смешно, да? А мне не смешно.",
                "Найдёшь — отолью тебе пару, что не промокнет в облаке.",
                "Сапоги Коваль «Угольный шаг»", ArmorDir + "/Clothing_ARM_03_BRONZE_FEET.asset", false, 4),

            new SmithSpec("composite", "free", "Ханс", "Мюллер",
                "City", "PC_Char_City_LowerCraftsman_APOSE_v02",
                "Композит я собираю сам. Поэтому и цену держу сам.",
                "Наплечники, луки, накладки. Свободная торговля, свободный вес.",
                "Торг — моя работа. Но смолу я не отдам за спасибо.",
                "Только композит. Гильдии не люблю, но волокно у них лучшее.",
                "Мне нужен композитный лист с гербом гильдии. Не для продажи — для заказа.",
                "Принесёшь — сделаю наплечники, что выдержат и кулак, и ветер.",
                "Наплечники Мюллера «Северный ветер»", ArmorDir + "/Clothing_ARM_02_COMPOSITE_SHOULDERS.asset", false, 4)
        };

        private static string NpcIdFor(int i) { return "npc_blacksmith_primum_" + (i + 1).ToString("000"); }
        private static string TreeIdFor(int i) { return "dlg_blacksmith_primum_" + (i + 1).ToString("000"); }
        private static string DefPathFor(int i) { return DefDir + "/Blacksmith_" + (i + 1).ToString("000") + ".asset"; }
        private static string TablePathFor(int i) { return TableDir + "/Blacksmith_" + (i + 1).ToString("000") + "_Table.asset"; }
        private static string TreePathFor(int i) { return TreeDir + "/" + TreeIdFor(i) + ".asset"; }
        private static string ConfigPathFor(int i) { return ConfigDir + "/BlacksmithConfig_" + NpcIdFor(i) + ".asset"; }
        private static string SceneObjectName(int i) { return "BLACKSMITH_" + (i + 1).ToString("000") + "_" + Specs[i].First + "_" + Specs[i].Last; }

        public static string Preview()
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("SPECS=" + Specs.Length);
                var names = new HashSet<string>();
                foreach (var s in Specs) if (!names.Add(s.FullName)) sb.AppendLine("DUP NAME " + s.FullName);
                var tierCounts = new Dictionary<string, int>();
                var facCounts = new Dictionary<string, int>();
                foreach (var s in Specs)
                {
                    int c; tierCounts.TryGetValue(s.TierKey, out c); tierCounts[s.TierKey] = c + 1;
                    facCounts.TryGetValue(s.FactionKey, out c); facCounts[s.FactionKey] = c + 1;
                }
                foreach (var k in Tiers.Keys)
                {
                    int c; tierCounts.TryGetValue(k, out c);
                    sb.AppendLine("TIER " + k + " smiths=" + c + " mask=" + Tiers[k].Mask + " saleMult=" + Tiers[k].SaleMultiplier);
                }
                foreach (var k in facCounts.Keys) sb.AppendLine("FACTION " + k + " smiths=" + facCounts[k]);
                var db = AssetDatabase.LoadAssetAtPath<QuestDatabase>(DatabasePath);
                sb.AppendLine("QuestDatabase=" + (db != null) + " npcs=" + (db != null && db.npcs != null ? db.npcs.Length : -1));
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                sb.AppendLine("Prefab=" + (prefab != null));
                foreach (var key in new[] { "bronze", "steel", "composite", "antigrav" })
                {
                    var t = Tiers[key];
                    var mat = string.IsNullOrEmpty(t.MaterialPath) ? null : AssetDatabase.LoadAssetAtPath<ItemData>(t.MaterialPath);
                    sb.AppendLine("MATERIAL " + key + "=" + (mat != null ? DisplayItemName(mat) : "<not sold>"));
                    int missing = 0;
                    foreach (var p in ArmorParts) if (AssetDatabase.LoadAssetAtPath<ClothingItemData>(ArmorPath(t, p)) == null) missing++;
                    foreach (var f in t.WeaponFiles) if (AssetDatabase.LoadAssetAtPath<WeaponItemData>(WeaponDir + "/Weapon_" + f + ".asset") == null) missing++;
                    sb.AppendLine("PRODUCTS " + key + " missing=" + missing);
                }
                return sb.ToString();
            }
            catch (Exception ex) { return "EXCEPTION: " + ex; }
        }

        public static string CreateAssets()
        {
            try
            {
                EnsureFolder(DefDir);
                EnsureFolder(TableDir);
                EnsureFolder(TreeDir);
                EnsureFolder(ConfigDir);
                EnsureFolder(ItemDir);
                CreateMaterials();

                var thoughts = AssetDatabase.LoadAssetAtPath<FactionDefinition>(GuildThoughtsPath);
                var creation = AssetDatabase.LoadAssetAtPath<FactionDefinition>(GuildCreationPath);
                var free = AssetDatabase.LoadAssetAtPath<FactionDefinition>(FreeTradersPath);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                var db = AssetDatabase.LoadAssetAtPath<QuestDatabase>(DatabasePath);
                if (thoughts == null) return "GuildOfThoughts faction missing";
                if (creation == null) return "GuildOfCreation faction missing";
                if (free == null) return "FreeTraders faction missing";
                if (prefab == null) return "Canonical Mira prefab missing";
                if (db == null) return "QuestDatabase missing";

                var factions = new Dictionary<string, FactionDefinition>();
                factions["thoughts"] = thoughts; factions["creation"] = creation; factions["free"] = free;

                // Shared named armor kits per tier (fixes raw Clothing_ARM_* names in the shop UI).
                var armorByTier = new Dictionary<string, ItemData[]>();
                foreach (var tier in Tiers.Values)
                {
                    var parts = new ItemData[ArmorParts.Length];
                    for (int p = 0; p < ArmorParts.Length; p++)
                        parts[p] = CreateNamedArmor(tier, ArmorParts[p], ArmorPartNamesM[p], ArmorPartNamesF[p], ArmorPartNamesPl[p]);
                    armorByTier[tier.Key] = parts;
                }

                var warnings = new List<string>();
                var defs = new List<NpcDefinition>();
                var trees = new List<DialogTree>();

                for (int i = 0; i < Specs.Length; i++)
                {
                    var spec = Specs[i];
                    var tier = Tiers[spec.TierKey];
                    var faction = factions[spec.FactionKey];

                    var material = string.IsNullOrEmpty(tier.MaterialPath) ? null : AssetDatabase.LoadAssetAtPath<ItemData>(tier.MaterialPath);
                    var resource = AssetDatabase.LoadAssetAtPath<ItemData>(tier.ResourcePath);
                    if (tier.Key != "antigrav" && material == null) warnings.Add("missing material " + tier.Key);
                    if (resource == null) warnings.Add("missing upgrade resource " + tier.Key);

                    var signature = CreateSignature(spec, tier);
                    if (signature == null) warnings.Add("missing signature base " + spec.SignatureBasePath);

                    // 1) Personal merchant table
                    var table = LoadOrCreate<NpcMerchantTable>(TablePathFor(i));
                    table.shopTitle = "Кузница: " + spec.FullName + " — " + tier.Title;
                    table.priceMultiplier = tier.SaleMultiplier;
                    table.allowPlayerSellToNpc = true;
                    table.sellBackPriceMultiplier = 0.35f + (i % 3) * 0.05f;
                    table.enableReputationDiscount = true;
                    table.maxReputationDiscountRatio = MerchantPriceResolver.DefaultMaxDiscountRatio;
                    table.maxReputationMarkupRatio = MerchantPriceResolver.DefaultMaxMarkupRatio;
                    table.refuseTradeOnLowReputation = true;
                    table.refuseTradeNpcAttitudeThreshold = MerchantPriceResolver.DefaultRefuseNpcAttitude;
                    table.refuseTradeFactionRepThreshold = MerchantPriceResolver.DefaultRefuseFactionRep;
                    table.refuseTradeStandingScoreThreshold = MerchantPriceResolver.DefaultRefuseStandingScore;
                    table.items = BuildEntries(i, tier, material, signature, armorByTier[tier.Key]);
                    EditorUtility.SetDirty(table);

                    // 2) Blacksmith config: exactly one tier, no second material type.
                    var config = LoadOrCreate<NpcBlacksmithConfig>(ConfigPathFor(i));
                    config.smithyTitle = "Кузница: " + spec.FullName + " — " + tier.Title;
                    config.allowedTiers = tier.Mask;
                    config.priceMultiplier = tier.Key == "antigrav" ? 2.0f : 1.0f;
                    config.creditsOnlyMarkupMultiplier = tier.Key == "antigrav" ? 3.0f : 2.35f;
                    config.enableReputationDiscount = true;
                    config.maxReputationDiscountRatio = MerchantPriceResolver.DefaultMaxDiscountRatio;
                    config.maxReputationMarkupRatio = MerchantPriceResolver.DefaultMaxMarkupRatio;
                    config.refuseServiceOnLowReputation = true;
                    config.tierOverrides = new[]
                    {
                        new BlacksmithTierConfigEntry
                        {
                            tier = tier.UpTier,
                            customResourceItem = resource,
                            requiredResourceCount = 1,
                            minNpcAttitude = -100,
                            minFactionReputation = -100
                        }
                    };
                    EditorUtility.SetDirty(config);

                    // 3) Npc definition
                    var def = LoadOrCreate<NpcDefinition>(DefPathFor(i));
                    def.npcId = NpcIdFor(i);
                    def.displayName = spec.FullName;
                    def.factionRef = faction;
                    def.faction = LegacyFaction(spec.FactionKey);
                    def.portrait = null;
                    def.prefab = prefab;
                    def.animatorTriggerPrefix = "";
                    def.questOffers = new string[0];
                    def.questOfferRefs = new QuestDefinition[0];
                    def.questTurnIns = new string[0];
                    def.questTurnInRefs = new QuestDefinition[0];
                    def.services = NpcService.Trade | NpcService.Blacksmith;
                    def.merchantTable = table;
                    def.sellAllItemsForTesting = false;
                    def.testModeDefaultPrice = 25;
                    def.allowPlayerSellInTestMode = true;
                    def.enableBlacksmith = true;
                    def.blacksmithConfig = config;
                    def.blacksmithAllowedTiers = tier.Mask;
                    def.blacksmithAllowAllTiersForTesting = false;
                    def.interactionRadius = 3f;
                    def.showGreeting = true;
                    def.greetingText = spec.Greeting;
                    def.attitudeLinks = new AttitudeLink[0];
                    def.personalAttitudeMin = -100;
                    def.personalAttitudeMax = 200;
                    def.voicePrefix = "";
                    EditorUtility.SetDirty(def);

                    // 4) Dialog tree with a future quest hook node.
                    var tree = LoadOrCreate<DialogTree>(TreePathFor(i));
                    tree.treeId = TreeIdFor(i);
                    tree.displayName = "Кузнец: " + spec.FullName + " (" + tier.Title + ")";
                    tree.rootNodeId = "greeting";
                    tree.nodes = BuildNodes(spec, def, tier, i);
                    tree.localizationTable = null;
                    EditorUtility.SetDirty(tree);

                    def.defaultDialogTree = tree;
                    EditorUtility.SetDirty(def);

                    defs.Add(def);
                    trees.Add(tree);
                }

                // 5) Register in QuestDatabase, additively.
                var npcList = new List<NpcDefinition>(db.npcs ?? new NpcDefinition[0]);
                foreach (var def in defs)
                    if (!npcList.Any(x => x != null && x.npcId == def.npcId)) npcList.Add(def);
                db.npcs = npcList.ToArray();

                var treeList = new List<DialogTree>(db.dialogTrees ?? new DialogTree[0]);
                foreach (var tree in trees)
                    if (!treeList.Any(x => x != null && x.treeId == tree.treeId)) treeList.Add(tree);
                db.dialogTrees = treeList.ToArray();

                var facList = new List<FactionDefinition>(db.factions ?? new FactionDefinition[0]);
                foreach (var f in new[] { thoughts, creation, free })
                    if (!facList.Any(x => x == f)) facList.Add(f);
                db.factions = facList.ToArray();
                EditorUtility.SetDirty(db);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                var sb = new System.Text.StringBuilder();
                sb.AppendLine("OK defs=" + defs.Count + " tables=" + defs.Count + " trees=" + trees.Count + " configs=" + defs.Count + " dbNpcs=" + db.npcs.Length);
                foreach (var w in warnings) sb.AppendLine("WARN " + w);
                return sb.ToString();
            }
            catch (Exception ex) { return "EXCEPTION: " + ex; }
        }

        public static string PlaceInScene()
        {
            try
            {
                if (EditorApplication.isPlaying) return "Refuse: Play Mode is running.";
                var scene = SceneManager.GetSceneByPath(WorldPath);
                if (!scene.IsValid() || !scene.isLoaded)
                    scene = EditorSceneManager.OpenScene(WorldPath, OpenSceneMode.Additive);

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(NpcAnimatorPath);
                if (prefab == null) return "Canonical Mira prefab missing";
                if (controller == null) return "NpcAnimator_Goblin override controller missing";

                var mira = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                    .FirstOrDefault(t => t.name == "[Mira]");
                if (mira == null) return "[Mira] not found in WorldScene_0_0";

                var container = scene.GetRootGameObjects().FirstOrDefault(r => r.name == GroupObjectName);
                if (container == null)
                {
                    // The group must live in WorldScene_0_0, not in whichever scene happens to be active.
                    for (int s = 0; s < SceneManager.sceneCount && container == null; s++)
                    {
                        var other = SceneManager.GetSceneAt(s);
                        if (!other.IsValid() || !other.isLoaded || other == scene) continue;
                        container = other.GetRootGameObjects().FirstOrDefault(r => r.name == GroupObjectName);
                        if (container != null) SceneManager.MoveGameObjectToScene(container, scene);
                    }
                }
                if (container == null)
                {
                    container = new GameObject(GroupObjectName);
                    SceneManager.MoveGameObjectToScene(container, scene);
                    container.transform.position = Vector3.zero;
                    container.transform.rotation = Quaternion.identity;
                    container.transform.localScale = Vector3.one;
                }

                var positions = ComputePositions(mira.position, Specs.Length);
                int created = 0, updated = 0, errors = 0;
                var log = new System.Text.StringBuilder();

                for (int i = 0; i < Specs.Length; i++)
                {
                    var spec = Specs[i];
                    var def = AssetDatabase.LoadAssetAtPath<NpcDefinition>(DefPathFor(i));
                    if (def == null) { errors++; log.AppendLine("MISSING DEF " + DefPathFor(i)); continue; }

                    string objName = SceneObjectName(i);
                    var existing = container.transform.Find(objName);
                    GameObject go;
                    if (existing == null)
                    {
                        go = PrefabUtility.InstantiatePrefab(prefab, container.transform) as GameObject;
                        if (go == null) { errors++; log.AppendLine("INSTANTIATE FAIL " + objName); continue; }
                        go.name = objName;
                        created++;
                    }
                    else
                    {
                        go = existing.gameObject;
                        updated++;
                    }

                    go.transform.position = positions[i];
                    Vector3 look = mira.position - positions[i];
                    look.y = 0f;
                    go.transform.rotation = look.sqrMagnitude > 0.001f ? Quaternion.LookRotation(look.normalized, Vector3.up) : Quaternion.identity;

                    var result = ApplyOverrides(go, def, spec, scene);
                    if (!string.IsNullOrEmpty(result)) { errors++; log.AppendLine(result); }

                    string modelPath = ModelPath(spec.ModelCategory, spec.ModelName);
                    string error;
                    if (!SwapModel(go, modelPath, controller, out error)) { errors++; log.AppendLine("MODEL FAIL " + spec.FullName + " :: " + error); }
                }

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) return "WorldScene_0_0 save failed";
                return "OK placed=" + Specs.Length + " created=" + created + " updated=" + updated + " errors=" + errors +
                       (log.Length > 0 ? "\n" + log.ToString() : "");
            }
            catch (Exception ex) { return "EXCEPTION: " + ex; }
        }

        public static string ApplyFactionsAndModels()
        {
            try
            {
                if (EditorApplication.isPlaying) return "Refuse: Play Mode is running.";
                var scene = SceneManager.GetSceneByPath(WorldPath);
                if (!scene.IsValid() || !scene.isLoaded) return "WorldScene_0_0 is not loaded";
                var container = scene.GetRootGameObjects().FirstOrDefault(r => r.name == GroupObjectName);
                if (container == null) return GroupObjectName + " container missing";

                var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(NpcAnimatorPath);
                if (controller == null) return "NpcAnimator_Goblin override controller missing";
                var factions = new Dictionary<string, FactionDefinition>
                {
                    { "thoughts", AssetDatabase.LoadAssetAtPath<FactionDefinition>(GuildThoughtsPath) },
                    { "creation", AssetDatabase.LoadAssetAtPath<FactionDefinition>(GuildCreationPath) },
                    { "free", AssetDatabase.LoadAssetAtPath<FactionDefinition>(FreeTradersPath) }
                };
                foreach (var pair in factions) if (pair.Value == null) return "Faction missing: " + pair.Key;

                int changed = 0, errors = 0;
                var log = new System.Text.StringBuilder();
                for (int i = 0; i < Specs.Length; i++)
                {
                    var spec = Specs[i];
                    var def = AssetDatabase.LoadAssetAtPath<NpcDefinition>(DefPathFor(i));
                    if (def == null) { errors++; log.AppendLine("MISSING DEF " + DefPathFor(i)); continue; }
                    var faction = factions[spec.FactionKey];
                    def.factionRef = faction;
                    def.faction = LegacyFaction(spec.FactionKey);
                    EditorUtility.SetDirty(def);

                    var child = container.transform.Find(SceneObjectName(i));
                    if (child == null) { errors++; log.AppendLine("MISSING SCENE NPC " + SceneObjectName(i)); continue; }

                    var social = child.GetComponent<NpcSocialBrain>();
                    if (social != null)
                    {
                        var so = new SerializedObject(social);
                        so.FindProperty("faction").objectReferenceValue = faction;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        PrefabUtility.RecordPrefabInstancePropertyModifications(social);
                    }

                    string error;
                    if (!SwapModel(child.gameObject, ModelPath(spec.ModelCategory, spec.ModelName), controller, out error))
                    { errors++; log.AppendLine("MODEL FAIL " + spec.FullName + " :: " + error); continue; }
                    changed++;
                }

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) return "WorldScene_0_0 save failed";
                AssetDatabase.SaveAssets();
                return "OK changed=" + changed + " errors=" + errors + (log.Length > 0 ? "\n" + log.ToString() : "");
            }
            catch (Exception ex) { return "EXCEPTION: " + ex; }
        }

        public static string BakeFo()
        {
            try
            {
                if (EditorApplication.isPlaying) return "Refuse: Play Mode is running.";
                var catalog = AssetDatabase.LoadAssetAtPath<GlobalMotionSceneCatalog>(CatalogPath);
                var profile = AssetDatabase.LoadAssetAtPath<GlobalMotionNetworkProfile>(ProfilePath);
                if (catalog == null) return "Catalog missing: " + CatalogPath;
                if (profile == null) return "Profile missing: " + ProfilePath;

                var scene = SceneManager.GetSceneByPath(WorldPath);
                if (!scene.IsValid() || !scene.isLoaded) return "WorldScene_0_0 is not loaded";
                if (scene.isDirty) return "WorldScene_0_0 is dirty; save it first";

                string guid = AssetDatabase.AssetPathToGUID(WorldPath);
                if (string.IsNullOrEmpty(guid)) return "WorldScene_0_0 guid not found";

                GlobalSceneSource source = null;
                foreach (var s in catalog.Data.scenes) if (s != null && s.sceneGuid == guid) { source = s; break; }
                if (source == null) return "Catalog has no source block for WorldScene_0_0";

                var candidates = new HashSet<GameObject>();
                foreach (var r in scene.GetRootGameObjects())
                {
                    candidates.Add(r);
                    foreach (var no in r.GetComponentsInChildren<Unity.Netcode.NetworkObject>(true))
                        if (no != null) candidates.Add(no.gameObject);
                }

                var ids = new Dictionary<GameObject, string>();
                foreach (var go in candidates)
                {
                    string sid = AuditGlobalSceneCatalog.SourceId(go);
                    if (!GlobalSceneCatalogCompiler.IsSourceId(sid, guid))
                        return "Transient identity (scene not saved?): " + go.name + " -> " + sid;
                    ids[go] = sid;

                    var marker = go.GetComponent<GlobalSceneSourceMarker>();
                    if (marker == null) marker = go.AddComponent<GlobalSceneSourceMarker>();
                    var mso = new SerializedObject(marker);
                    mso.FindProperty("_sourceId").stringValue = sid;
                    mso.FindProperty("_frameId").intValue = 0;
                    mso.FindProperty("_activateWhenReady").boolValue = false;
                    mso.ApplyModifiedPropertiesWithoutUndo();
                }

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) return "WorldScene_0_0 save failed after markers";

                var obsList = new List<GlobalSceneObservation>();
                foreach (var pair in ids)
                {
                    var go = pair.Key;
                    Transform parent = go.transform.parent;
                    string parentSid = "";
                    while (parent != null)
                    {
                        if (ids.ContainsKey(parent.gameObject)) { parentSid = ids[parent.gameObject]; break; }
                        parent = parent.parent;
                    }
                    bool missing = false;
                    string hash = AuditGlobalSceneCatalog.LayoutHash(go, out missing);
                    if (missing) return "Missing script/component in subtree: " + go.name;

                    var obs = new GlobalSceneObservation();
                    obs.sourceId = pair.Value;
                    obs.parentSourceId = parentSid;
                    obs.isRoot = go.transform.parent == null;
                    obs.isNetworkObject = go.GetComponent<Unity.Netcode.NetworkObject>() != null;
                    obs.layoutHash = hash;
                    obsList.Add(obs);
                }
                obsList.Sort((a, b) => string.CompareOrdinal(a.sourceId, b.sourceId));
                source.observations = obsList.ToArray();
                source.dependencyHash = AssetDatabase.GetAssetDependencyHash(WorldPath).ToString();
                source.saved = true;
                source.inspectedComplete = true;

                var byId = new Dictionary<string, GlobalSceneEntry>();
                foreach (var e in catalog.Data.entries) if (e != null && e.sceneGuid == guid) byId[e.sourceId] = e;

                var worldEntries = new List<GlobalSceneEntry>();
                int added = 0;
                foreach (var obs in obsList)
                {
                    GlobalSceneEntry e;
                    if (byId.TryGetValue(obs.sourceId, out e))
                    {
                        if (e.parentSourceId != obs.parentSourceId)
                            return "Parent drift for " + obs.sourceId + ": catalog=" + e.parentSourceId + " live=" + obs.parentSourceId;
                        worldEntries.Add(e);
                    }
                    else
                    {
                        e = new GlobalSceneEntry();
                        e.sceneGuid = guid;
                        e.sourceId = obs.sourceId;
                        e.parentSourceId = obs.parentSourceId;
                        e.reviewNote = "T-SMITH20: PRIMUM blacksmith NPC on the canonical [Mira] prefab; authored scene content reviewed as Unmanaged (FO leaves it to ScenePlacedObjectSpawner/NGO).";
                        e.treatment = GlobalSceneTreatment.Unmanaged;
                        e.ownership = obs.isNetworkObject ? GlobalSceneOwnership.SceneOwnedNetworkGameplay : GlobalSceneOwnership.AuthoredSceneContent;
                        e.spatial = false;
                        e.poseKind = GlobalScenePoseKind.None;
                        worldEntries.Add(e);
                        added++;
                    }
                }

                var obsSet = new HashSet<string>();
                foreach (var o in obsList) obsSet.Add(o.sourceId);
                foreach (var e in catalog.Data.entries)
                    if (e != null && e.sceneGuid == guid && !obsSet.Contains(e.sourceId))
                        return "Phantom catalog entry (no live object): " + e.sourceId;

                var allEntries = new List<GlobalSceneEntry>();
                foreach (var e in catalog.Data.entries) if (e != null && e.sceneGuid != guid) allEntries.Add(e);
                allEntries.AddRange(worldEntries);
                catalog.Data.entries = allEntries.ToArray();
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssets();

                GlobalScenePlan plan;
                string err;
                if (!GlobalSceneCatalogCompiler.TryCompile(catalog.Data, out plan, out err))
                    return "Catalog compile failed: " + err;

                string hex = GlobalMotionNetworkContract.DigestHex(plan.CopyDigest());
                var pso = new SerializedObject(profile);
                pso.FindProperty("_sceneLayoutDigest").stringValue = hex;
                pso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssets();

                GlobalScenePlan plan2;
                if (!GlobalSceneCatalogCompiler.TryCompile(catalog.Data, out plan2, out err))
                    return "Recompile failed: " + err;
                byte[] digest;
                if (!GlobalSceneCatalogCompiler.TryMatchDigest(plan2, profile.SceneLayoutDigest, out digest))
                    return "Digest mismatch after apply";

                return "OK entries=" + plan2.SpawnOrder.Count + " worldObs=" + obsList.Count + " addedEntries=" + added + " digest=" + hex.Substring(0, 16) + "...";
            }
            catch (Exception ex) { return "EXCEPTION: " + ex; }
        }

        public static string VerifyAll()
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                var tierCounts = new Dictionary<string, int>();
                var facCounts = new Dictionary<string, int>();
                int errors = 0;

                foreach (var spec in Specs)
                {
                    int c; tierCounts.TryGetValue(spec.TierKey, out c); tierCounts[spec.TierKey] = c + 1;
                    facCounts.TryGetValue(spec.FactionKey, out c); facCounts[spec.FactionKey] = c + 1;
                }
                foreach (var pair in tierCounts) sb.AppendLine("TIER " + pair.Key + "=" + pair.Value);
                foreach (var pair in facCounts) sb.AppendLine("FACTION " + pair.Key + "=" + pair.Value);
                if (tierCounts["bronze"] != 6 || tierCounts["steel"] != 7 || tierCounts["composite"] != 6 || tierCounts["antigrav"] != 1)
                { errors++; sb.AppendLine("ERROR tier distribution expected 6/7/6/1"); }
                if (facCounts["thoughts"] != 13 || facCounts["creation"] != 5 || facCounts["free"] != 2)
                { errors++; sb.AppendLine("ERROR faction distribution expected 13/5/2"); }

                var scene = SceneManager.GetSceneByPath(WorldPath);
                var container = scene.IsValid() && scene.isLoaded
                    ? scene.GetRootGameObjects().FirstOrDefault(r => r.name == GroupObjectName)
                    : null;
                if (container == null) { errors++; sb.AppendLine("ERROR scene group missing"); }
                else if (container.transform.childCount != Specs.Length)
                { errors++; sb.AppendLine("ERROR scene children=" + container.transform.childCount); }

                var mira = scene.IsValid() && scene.isLoaded
                    ? scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == "[Mira]")
                    : null;

                var navAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.AI.NavMeshData>(NavMeshPath);
                UnityEngine.AI.NavMeshDataInstance navInst = default;
                if (navAsset != null) navInst = UnityEngine.AI.NavMesh.AddNavMeshData(navAsset);
                var navPositions = new List<Vector3>();
                try
                {
                    for (int i = 0; i < Specs.Length; i++)
                    {
                        var spec = Specs[i];
                        var def = AssetDatabase.LoadAssetAtPath<NpcDefinition>(DefPathFor(i));
                        var cfg = AssetDatabase.LoadAssetAtPath<NpcBlacksmithConfig>(ConfigPathFor(i));
                        var table = AssetDatabase.LoadAssetAtPath<NpcMerchantTable>(TablePathFor(i));
                        if (def == null || cfg == null || table == null) { errors++; sb.AppendLine("ERROR assets " + spec.FullName); continue; }
                        if (!string.IsNullOrEmpty(def.npcId) && def.npcId != NpcIdFor(i)) { errors++; sb.AppendLine("ERROR id " + spec.FullName); }
                        if (!def.enableBlacksmith || def.blacksmithConfig != cfg) { errors++; sb.AppendLine("ERROR blacksmith link " + spec.FullName); }
                        if (cfg.allowedTiers != Tiers[spec.TierKey].Mask) { errors++; sb.AppendLine("ERROR tier " + spec.FullName + " " + cfg.allowedTiers); }
                        if (def.factionRef == null || def.factionRef.name != FactionAssetName(spec.FactionKey)) { errors++; sb.AppendLine("ERROR faction " + spec.FullName); }
                        if (Mathf.Abs(table.priceMultiplier - Tiers[spec.TierKey].SaleMultiplier) > 0.001f) { errors++; sb.AppendLine("ERROR price mult " + spec.FullName); }

                        var items = table.items ?? new NpcMerchantItemEntry[0];
                        int productCount = 0, materialCount = 0, rawAntigrav = 0;
                        foreach (var e in items)
                        {
                            if (e == null || e.item == null) { errors++; sb.AppendLine("ERROR empty item " + spec.FullName); continue; }
                            if (e.item.itemName == spec.SignatureName) productCount++;
                            if (e.item.itemType == ItemType.Antigrav && e.item.equipSlot == EquipSlot.None) rawAntigrav++;
                            if (Tiers[spec.TierKey].MaterialPath != null && AssetDatabase.GetAssetPath(e.item) == Tiers[spec.TierKey].MaterialPath) materialCount++;
                        }
                        if (productCount != 1) { errors++; sb.AppendLine("ERROR signature entries " + spec.FullName + "=" + productCount); }
                        if (items.Length < 9) { errors++; sb.AppendLine("ERROR too few entries " + spec.FullName + "=" + items.Length); }
                        if (spec.TierKey == "antigrav" && rawAntigrav > 0) { errors++; sb.AppendLine("ERROR antigrav smith sells raw antigrav"); }
                        if (spec.TierKey != "antigrav" && materialCount != 1) { errors++; sb.AppendLine("ERROR material entries " + spec.FullName + "=" + materialCount); }

                        if (container != null)
                        {
                            var child = container.transform.Find(SceneObjectName(i));
                            if (child == null) { errors++; sb.AppendLine("ERROR scene npc " + spec.FullName); }
                            else
                            {
                                navPositions.Add(child.position);
                                if (mira != null && Vector3.Distance(child.position, mira.position) > 30f)
                                { errors++; sb.AppendLine("ERROR far from mira " + spec.FullName); }
                                var ctrl = child.GetComponent<NpcController>();
                                if (ctrl == null || ctrl.Definition != def) { errors++; sb.AppendLine("ERROR controller def " + spec.FullName); }
                                var social = child.GetComponent<NpcSocialBrain>();
                                if (social == null || social.faction == null || social.faction.name != FactionAssetName(spec.FactionKey))
                                { errors++; sb.AppendLine("ERROR social faction " + spec.FullName); }
                                UnityEngine.AI.NavMeshHit hit;
                                if (navAsset != null && !UnityEngine.AI.NavMesh.SamplePosition(child.position, out hit, 2f, UnityEngine.AI.NavMesh.AllAreas))
                                { errors++; sb.AppendLine("ERROR off navmesh " + spec.FullName); }
                            }
                        }
                    }
                }
                finally
                {
                    if (navAsset != null) UnityEngine.AI.NavMesh.RemoveNavMeshData(navInst);
                }

                for (int a = 0; a < navPositions.Count; a++)
                    for (int b = a + 1; b < navPositions.Count; b++)
                        if (Vector3.Distance(navPositions[a], navPositions[b]) < 2.4f)
                        { errors++; sb.AppendLine("ERROR overlap " + SceneObjectName(a) + " / " + SceneObjectName(b)); }

                sb.AppendLine(errors == 0 ? "OK 20 blacksmiths verified" : ("ERRORS=" + errors));
                return sb.ToString();
            }
            catch (Exception ex) { return "EXCEPTION: " + ex; }
        }

        // ── items ──

        private static ItemData CreateNamedArmor(TierMeta tier, string part, string nameM, string nameF, string namePl)
        {
            string basePath = ArmorPath(tier, part);
            var baseItem = AssetDatabase.LoadAssetAtPath<ClothingItemData>(basePath);
            if (baseItem == null) return null;

            string path = ItemDir + "/Forge_" + tier.Key + "_ARM_" + part + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<ClothingItemData>(path);
            ClothingItemData clone;
            if (existing != null) clone = existing;
            else
            {
                clone = UnityEngine.Object.Instantiate(baseItem);
                clone.name = System.IO.Path.GetFileNameWithoutExtension(path);
                AssetDatabase.CreateAsset(clone, path);
            }

            string display;
            if (!string.IsNullOrEmpty(nameM)) display = tier.AdjM + " " + nameM;
            else if (!string.IsNullOrEmpty(nameF)) display = tier.AdjF + " " + nameF;
            else display = tier.AdjPl + " " + namePl;
            clone.itemName = display;
            clone.description = "Кованая работа члена кузнечного цеха PRIMUM. Материал: " + tier.Title.ToLowerInvariant() + ". Комплект собран по одной мерке.";
            EditorUtility.SetDirty(clone);
            return clone;
        }

        private static void CreateMaterials()
        {
            CreateMaterial(BronzeMaterialPath, BronzeIngotBase, "Бронзовый слиток",
                "Слиток кузнечной бронзы. Медь, олово и клеймо цеха.", 30, 0.6f);
            CreateMaterial(SteelMaterialPath, SteelIngotBase, "Стальной слиток",
                "Слиток закалённой стали. Годится для ковки и улучшения снаряжения.", 45, 0.7f);
            CreateMaterial(CompositeMaterialPath, CompositeIngotBase, "Композитный слиток",
                "Прессованный композитный брусок. Волокно, смола и точная геометрия.", 80, 0.4f);
        }

        private static void CreateMaterial(string path, string basePath, string name, string description, int price, float weight)
        {
            var existing = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (existing != null)
            {
                existing.itemName = name;
                existing.description = description;
                existing.itemType = ItemType.Resources;
                existing.basePrice = price;
                existing.maxStack = 50;
                existing.weightKg = weight;
                EditorUtility.SetDirty(existing);
                return;
            }

            var baseItem = AssetDatabase.LoadAssetAtPath<ItemData>(basePath);
            if (baseItem == null) return;
            var clone = UnityEngine.Object.Instantiate(baseItem);
            clone.name = System.IO.Path.GetFileNameWithoutExtension(path);
            clone.itemName = name;
            clone.description = description;
            clone.itemType = ItemType.Resources;
            clone.equipSlot = EquipSlot.None;
            clone.basePrice = price;
            clone.maxStack = 50;
            clone.weightKg = weight;
            AssetDatabase.CreateAsset(clone, path);
            EditorUtility.SetDirty(clone);
        }

        private static ItemData CreateSignature(SmithSpec spec, TierMeta tier)
        {
            var baseItem = AssetDatabase.LoadAssetAtPath<ItemData>(spec.SignatureBasePath);
            if (baseItem == null) return null;
            string path = ItemDir + "/Forge_Signature_" + (Array.IndexOf(Specs, spec) + 1).ToString("000") + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (existing != null)
            {
                existing.itemName = spec.SignatureName;
                EditorUtility.SetDirty(existing);
                return existing;
            }

            var clone = UnityEngine.Object.Instantiate(baseItem);
            clone.name = System.IO.Path.GetFileNameWithoutExtension(path);
            clone.itemName = spec.SignatureName;
            clone.description = "Именная работа " + spec.FullName + ". " + tier.Title + ", клеймо мастера. Второй такой же вещи в городе нет.";
            if (spec.SignatureIsWeapon)
            {
                var w = clone as WeaponItemData;
                if (w != null)
                {
                    w.baseDamage += spec.SignatureBonus;
                    w.critModifier += 3;
                }
            }
            else
            {
                var c = clone as ClothingItemData;
                if (c != null) c.armorDefense += spec.SignatureBonus;
            }
            AssetDatabase.CreateAsset(clone, path);
            EditorUtility.SetDirty(clone);
            return clone;
        }

        private static NpcMerchantItemEntry[] BuildEntries(int index, TierMeta tier, ItemData material, ItemData signature, ItemData[] armor)
        {
            var list = new List<NpcMerchantItemEntry>();
            if (material != null) list.Add(Entry(material, -1));
            if (signature != null) list.Add(Entry(signature, 1));
            if (armor != null)
                foreach (var a in armor) if (a != null) list.Add(Entry(a, -1));

            int take = Math.Min(3, tier.WeaponFiles.Length);
            for (int k = 0; k < take; k++)
            {
                string file = tier.WeaponFiles[(index * 3 + k) % tier.WeaponFiles.Length];
                var weapon = AssetDatabase.LoadAssetAtPath<WeaponItemData>(WeaponDir + "/Weapon_" + file + ".asset");
                if (weapon != null) list.Add(Entry(weapon, -1));
            }
            return list.ToArray();
        }

        private static NpcMerchantItemEntry Entry(ItemData item, int stock)
        {
            return new NpcMerchantItemEntry
            {
                item = item,
                customBuyPrice = 0,
                customSellPrice = 0,
                stock = stock,
                minNpcAttitude = -100,
                minFactionReputation = -100,
                requiredQuest = null,
                requiredQuestId = ""
            };
        }

        // ── dialogue ──

        private static DialogueNode[] BuildNodes(SmithSpec spec, NpcDefinition def, TierMeta tier, int index)
        {
            var greeting = Node("greeting", def, index, spec.Greeting, "neutral", new[]
            {
                Edge("Покажите товар", "browse"),
                Edge("Что вы куёте?", "forge"),
                Edge("Есть работа?", "hook"),
                Edge("Пока", "", true)
            });

            var browse = Node("browse", def, index, spec.Browse, "thoughtful", new[]
            {
                Edge("Спасибо, посмотрю", "", true),
                Edge("Дороговато", "haggle"),
                Edge("Назад", "greeting")
            });

            var haggle = Node("haggle", def, index, spec.Haggle, "neutral", new[]
            {
                Edge("Ладно, беру", "", true),
                Edge("Подумаю", "", true)
            });

            var forge = Node("forge", def, index, spec.Forge, "thoughtful", new[]
            {
                Edge("Покажите товар", "browse"),
                Edge("Как насчёт заказа?", "hook"),
                Edge("Понял", "", true)
            });

            var hook = Node("hook", def, index, spec.Hook, "neutral", new[]
            {
                Edge("Я возьмусь", "hook_accept"),
                Edge("Не сейчас", "", true)
            });

            var accept = Node("hook_accept", def, index, spec.HookAccept, "thoughtful", new[]
            {
                Edge("Договорились", "", true)
            });

            return new[] { greeting, browse, haggle, forge, hook, accept };
        }

        private static DialogueNode Node(string id, NpcDefinition def, int index, string text, string emotion, DialogueEdge[] edges)
        {
            return new DialogueNode
            {
                nodeId = id,
                speaker = MakeSpeaker(def, NpcIdFor(index)),
                text = text,
                portraitEmotion = emotion,
                edges = edges,
                onEnterActions = new DialogueAction[0]
            };
        }

        private static DialogueEdge Edge(string label, string target, bool end = false)
        {
            return new DialogueEdge
            {
                label = label,
                targetNodeId = end ? "" : target,
                condition = null,
                conditions = new DialogueCondition[0],
                action = end ? new DialogueAction { type = DialogueActionType.EndConversation } : null,
                hideIfUnavailable = true
            };
        }

        private static SpeakerRef MakeSpeaker(NpcDefinition def, string npcId)
        {
            return new SpeakerRef
            {
                speakerKind = SpeakerRef.Kind.Npc,
                refId = npcId,
                speakerNpc = def
            };
        }

        // ── scene ──

        private static Vector3[] ComputePositions(Vector3 mira, int count)
        {
            var navAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.AI.NavMeshData>(NavMeshPath);
            UnityEngine.AI.NavMeshDataInstance navInst = default;
            if (navAsset != null) navInst = UnityEngine.AI.NavMesh.AddNavMeshData(navAsset);
            try
            {
                const int Columns = 5;
                const float Step = 3.2f;
                Vector3 origin = mira + new Vector3(8f, 0f, -6f);
                var result = new Vector3[count];
                for (int i = 0; i < count; i++)
                {
                    int c = i % Columns;
                    int r = i / Columns;
                    Vector3 target = origin + new Vector3(c * Step, 0f, r * Step);
                    result[i] = Ground(target, mira.y);
                }
                return result;
            }
            finally
            {
                if (navAsset != null) UnityEngine.AI.NavMesh.RemoveNavMeshData(navInst);
            }
        }

        private static Vector3 Ground(Vector3 target, float fallbackY)
        {
            UnityEngine.AI.NavMeshHit navHit;
            if (UnityEngine.AI.NavMesh.SamplePosition(new Vector3(target.x, fallbackY, target.z), out navHit, 8f, UnityEngine.AI.NavMesh.AllAreas))
                return navHit.position + Vector3.up * 0.05f;

            RaycastHit hit;
            if (Physics.Raycast(new Vector3(target.x, fallbackY + 40f, target.z), Vector3.down, out hit, 120f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * 0.05f;
            return new Vector3(target.x, fallbackY, target.z);
        }

        private static string ApplyOverrides(GameObject go, NpcDefinition def, SmithSpec spec, Scene scene)
        {
            var ctrl = go.GetComponent<NpcController>();
            if (ctrl != null)
            {
                var so = new SerializedObject(ctrl);
                so.FindProperty("definition").objectReferenceValue = def;
                so.FindProperty("interactionDistance").floatValue = 3f;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.RecordPrefabInstancePropertyModifications(ctrl);
            }
            else return "NpcController missing: " + spec.FullName;

            var brain = go.GetComponent<NpcBrain>();
            if (brain != null)
            {
                var bso = new SerializedObject(brain);
                bso.FindProperty("_behaviorType").enumValueIndex = (int)NpcBrain.BehaviorType.Passive;
                bso.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.RecordPrefabInstancePropertyModifications(brain);
            }

            var social = go.GetComponent<NpcSocialBrain>();
            if (social != null)
            {
                var faction = AssetDatabase.LoadAssetAtPath<FactionDefinition>(FactionPathFor(spec.FactionKey));
                var sso = new SerializedObject(social);
                sso.FindProperty("faction").objectReferenceValue = faction;
                sso.FindProperty("idleActivity").enumValueIndex = (int)NpcIdleActivity.Wander;
                sso.FindProperty("wanderRadius").floatValue = 3f;
                sso.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.RecordPrefabInstancePropertyModifications(social);
            }

            TextMeshPro label = null;
            var labels = go.GetComponentsInChildren<TextMeshPro>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                if (label == null) label = labels[i];
                if (labels[i].gameObject.name == "Text (TMP)") { label = labels[i]; break; }
            }
            if (label != null)
            {
                label.enableAutoSizing = true;
                label.fontSizeMin = 12f;
                label.fontSizeMax = 36f;
                label.text = spec.FullName.ToUpperInvariant();
                PrefabUtility.RecordPrefabInstancePropertyModifications(label);
            }
            return null;
        }

        private static bool SwapModel(GameObject go, string fbxPath, RuntimeAnimatorController controller, out string error)
        {
            error = null;
            var visual = go.transform.Find("Visual");
            if (visual == null) { error = "no Visual child"; return false; }

            for (int i = visual.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(visual.GetChild(i).gameObject);

            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbx == null) { error = "missing fbx: " + fbxPath; return false; }

            var model = PrefabUtility.InstantiatePrefab(fbx, visual) as GameObject;
            if (model == null) { error = "instantiate failed: " + fbxPath; return false; }

            string shortName = System.IO.Path.GetFileNameWithoutExtension(fbxPath).Replace("_Rigged_NPC_Humanoid", "");
            model.name = "Model_" + shortName;
            model.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;

            var anim = model.GetComponent<Animator>();
            if (anim == null) anim = model.GetComponentInChildren<Animator>(true);
            if (anim != null)
            {
                anim.runtimeAnimatorController = controller;
                anim.applyRootMotion = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(anim);
            }
            return true;
        }

        // ── helpers ──

        private static string ArmorPath(TierMeta tier, string part)
        {
            return ArmorDir + "/Clothing_ARM_" + tier.Number + "_" + tier.Code + "_" + part + ".asset";
        }

        private static string ModelPath(string category, string name)
        {
            return "Assets/Generated_Models_Rigged_NPC/01_Characters/" + category + "/" + name + "/" + name + "_Rigged_NPC_Humanoid.fbx";
        }

        private static string FactionPathFor(string key)
        {
            if (key == "thoughts") return GuildThoughtsPath;
            if (key == "creation") return GuildCreationPath;
            return FreeTradersPath;
        }

        private static string FactionAssetName(string key)
        {
            if (key == "thoughts") return "GuildOfThoughts";
            if (key == "creation") return "GuildOfCreation";
            return "FreeTraders";
        }

        private static FactionId LegacyFaction(string key)
        {
            if (key == "thoughts") return FactionId.GuildOfThoughts;
            if (key == "creation") return FactionId.GuildOfCreation;
            return FactionId.FreeTraders;
        }

        private static string DisplayItemName(ItemData item)
        {
            if (item == null) return "<null>";
            return string.IsNullOrEmpty(item.itemName) ? item.name : item.itemName;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent)) parent = parent.Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
