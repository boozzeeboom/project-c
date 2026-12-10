#ifndef PROCEDURAL_BRICK_NOISE_INCLUDED
#define PROCEDURAL_BRICK_NOISE_INCLUDED

// ProceduralBrickNoise — object-space noise для КИРПИЧНОЙ СТЕНЫ (Brick).
//
// ПРАВИЛО (T-BRONZE01): функции, на которые ссылаются CF-ноды, — ОДНО-выходные
// (File-режим). Сигнатуры = порядок слотов CF-нод в графе. Новое поведение —
// новой функцией; существующие сигнатуры не менять (слоты связываются по номеру).
//
// У бронзы не заимствовано ничего: ни патины, ни Metallic, ни масок кромок
// (кромка стены — это край меша, а не признак материала; износа «до подложки»
// у кирпича не бывает).
//
// ГЛАВНОЕ ОТЛИЧИЕ ОТ МОСТОВОЙ (Cobble): кладка — РЕГУЛЯРНАЯ сетка, а не Worley.
// Кирпич имеет постоянный размер, ряды перевязаны, поэтому ячейки считаются
// floor/frac по масштабированным координатам. «Живость» даёт не разброс формы,
// а искривление сетки (JointWarp — кладку ведёт рука каменщика) и разброс тона
// кирпичей. Worley здесь отвечает ТОЛЬКО за поры и раковины.
//
// Слои:
//   ProceduralBrickJoints — швы раствора: ячейки кладки + перевязка, два шва
//                           разной ширины (вертикальный и горизонтальный)
//   ProceduralBrickTone   — тон каждого кирпича (хеш ячейки, постоянный внутри)
//   ProceduralBrickGrains — зерно: песок на лице кирпича и крупа раствора
//   ProceduralBrickPores  — поры и раковины (Worley F1, свой радиус у ячейки)
//   ProceduralBrickCracks — трещинки: тонкие борозды, идущие ВВЕРХ по стене
//   ProceduralBrickPatch  — общий примитив «пятно fbm»: высолы и грязь
//                           (порог ставится в графе — один рисунок, две роли)
//
// Хеш без sin (Hoskins-style). Всё считается из object-space координат (FO-safe):
// AbsoluteWorld не используется, при floating origin стена не «плывёт».
//
// РЕЛЬЕФ (см. docs/Materials/README.md, «Известная ошибка сборки»): три вида
// неровностей — швы, поры, трещины — плюс подъём кирпичей (BrickLift) собираются
// суммой с индивидуальным коэффициентом у каждого вида. Сила этой суммы задаётся
// свойством материала _Bump_Strength, ПОДКЛЮЧЁННЫМ к слоту Strength ноды
// Normal From Height. Оставлять слот Strength неподключённым нельзя: тогда в
// шейдер уходит шаблонный дефолт 0.01 и рельеф гасится в 100 раз.

float PCBrick_Hash13(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

float PCBrick_ValueNoise3(float3 p)
{
    float3 i = floor(p);
    float3 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);

    float n000 = PCBrick_Hash13(i + float3(0.0, 0.0, 0.0));
    float n100 = PCBrick_Hash13(i + float3(1.0, 0.0, 0.0));
    float n010 = PCBrick_Hash13(i + float3(0.0, 1.0, 0.0));
    float n110 = PCBrick_Hash13(i + float3(1.0, 1.0, 0.0));
    float n001 = PCBrick_Hash13(i + float3(0.0, 0.0, 1.0));
    float n101 = PCBrick_Hash13(i + float3(1.0, 0.0, 1.0));
    float n011 = PCBrick_Hash13(i + float3(0.0, 1.0, 1.0));
    float n111 = PCBrick_Hash13(i + float3(1.0, 1.0, 1.0));

    float nx00 = lerp(n000, n100, f.x);
    float nx10 = lerp(n010, n110, f.x);
    float nx01 = lerp(n001, n101, f.x);
    float nx11 = lerp(n011, n111, f.x);
    float ny0 = lerp(nx00, nx10, f.y);
    float ny1 = lerp(nx01, nx11, f.y);
    return lerp(ny0, ny1, f.z);
}

// ── Полоса пропускания (26.10, по образцу Cobble/Concrete/Wood/Glass/Iron) ─────────────
// Пиксель сцены ≈ 1.37 мм × дистанция: на дальнем плане шов/тон кирпича/зерно/пора/трещина мельче
// пикселя, и в рельефе это случайный наклон в каждом блоке 2×2 («шум при любом бампе»).
// Слой с периодом ≤ ~1.8 пикс сводится к среднему, ≥ ~4.5 пикс отдаётся целиком.
// Пороги = значения пользователя из PCCobble_Band (эталон). Сигнатуры CF не меняются.
float PCBrick_Footprint(float3 p)
{
    return max(length(ddx(p)), length(ddy(p)));
}

#define PCBRICK_BAND_LO 0.22
#define PCBRICK_BAND_HI 0.55
float PCBrick_Band(float3 p)
{
    return 1.0 - smoothstep(PCBRICK_BAND_LO, PCBRICK_BAND_HI, PCBrick_Footprint(p));
}

// ── Полоса для ДИСКРЕТНОГО слоя кладки (шаг 2af) ────────────────────────────────
// Тон кирпича — СТУПЕНЬ, а не шум: величина постоянна внутри кирпича и скачком меняется на
// его границе. Шаг 2ad привязал окно тона к окну ШВА (0.019/0.055 — кирпич 52 → 18
// пикселей), потому что шов на тех дистанциях уже гас в своё покрытие 0.14 и голая
// мозаика тона читалась как шум. Но ценой стало то, что дальше ~7 м стена ровная по
// цвету ВООБЩЕ: шов, тон, зерно, пятна — всё в среднем, дом на рабочей дистанции
// выглядит оштукатуренным (жалоба пользователя, скриншоты фронтальной стены).
// Причина была в шве, а не в тоне: шов гас не потому, что его нельзя разрешить, а
// потому, что полоса гнала его в константу по ширине самого шва при живом периоде
// ряда (шаг 2af в PCBrick_Joints: размытие с сохранением площади + полоса по
// ПЕРИОДУ). Раз граница кирпича теперь рисуется (размытой) до периода ~2 пикселя,
// тон гасится по своему периоду — теми же порогами, что у общего Band: полный
// рисунок при кирпиче ≥ ~4.5 пикселя, в среднее при ~1.8.
#define PCBRICK_CELL_BAND_LO 0.22
#define PCBRICK_CELL_BAND_HI 0.55
float PCBrick_CellBand(float3 gridSpace)
{
    // ВАЖНО: аргумент — КООРДИНАТА в единицах кладки, а пороги заданы в периодах на пиксель.
    // Меряется производная: иначе smoothstep сравнивал бы с порогом саму координату.
    float px = max(length(ddx(gridSpace)), length(ddy(gridSpace)));
    return 1.0 - smoothstep(PCBRICK_CELL_BAND_LO, PCBRICK_CELL_BAND_HI, px);
}

float PCBrick_Fbm3(float3 p, float detail)
{
    // октава мельче пикселя плавно уходит в своё среднее (0.5)
    float px = PCBrick_Footprint(p);
    float sum = 0.0;
    float amp = 0.5;
    float freq = 1.0;
    [unroll]
    for (int o = 0; o < 3; o++)
    {
        float w = 1.0 - smoothstep(PCBRICK_BAND_LO, PCBRICK_BAND_HI, px * freq);
        sum += amp * lerp(0.5, PCBrick_ValueNoise3(p * freq), w);
        freq *= max(1.1, detail);
        amp *= 0.5;
    }
    return sum / 0.875;
}

// Борозда = РАССТОЯНИЕ до «линии» fbm (там, где fbm проходит через 0.5):
// 0 на самой линии, 1 в стороне от неё. Нужно именно расстояние, а не обратная
// величина (1 − |2s − 1| в Ridge), потому что ширина борозды задаётся отдельным
// параметром Width.
float PCBrick_Groove(float s)
{
    return abs(s * 2.0 - 1.0);
}

// ── Оси проекции кладки ──────────────────────────────────────────────────────
// Кладка плоская. Раньше она ВСЕГДА ложилась на локальные XY: q = (x, y·Aspect).
// У горизонтальной грани (плита, пол, плоский парапет) Y не меняется вообще, поэтому
// горизонтальный шов не срабатывал ни разу, а тон кирпича менялся только по X —
// выходил один бесконечный кирпич, «тянуло по одной стороне». То же у грани с
// нормалью ±X: там постоянно X. UV к этому отношения не имеют — узор всегда считался
// из позиции, поэтому «плохая развёртка» тут ни при чём.
//
// Оси берутся из САМОЙ ГРАНИ: нормаль = cross(ddx, ddy) позиции. На плоской грани
// производные позиции постоянны, значит и нормаль постоянна — оси НЕ переключаются
// внутри грани и не мерцают; меняются они только на ребре, где и так проходит граница
// деталей. Берутся именно производные, а не нормаль вершины: та же величина, но
// гарантированно постоянная в пределах грани и не зависящая от TBN.
//   T — горизонталь в плоскости грани, вдоль ряда;
//   B — вверх по грани, поперёк ряда. B лежит В ПЛОСКОСТИ грани, поэтому на 45° скате
//       или скосе ряды идут ровно вверх, без растяжения в √2 и без вырождения
//       трипланара, где две проекции гасят друг друга.
// Оба вектора канонизированы по старшинству оси (доминирующая компонента > 0), чтобы
// соседние грани не получали зеркальную сетку. Для стен с нормалью ±Z это в точности
// прежние (x, y) — поведение на основном массиве стен не меняется.
void PCBrick_ProjAxes(float3 ObjectPos, out float3 T, out float3 B)
{
    float3 n = cross(ddx(ObjectPos), ddy(ObjectPos));
    float nl = length(n);
    // Пиксель на ребре грани или при косом падении даёт почти нулевую нормаль, и её
    // направление — мусор. Прежний порог 1e-12 такие пиксели пропускал, а от нормали
    // зависит ВСЯ раскладка кладки.
    n = (nl > 1e-6) ? n / nl : float3(0.0, 0.0, 1.0);

    // СНАП НОРМАЛИ (шаг 2ae) — корень шума на строго вертикальных гранях после шага 2aa.
    // ObjectPos интерполируется с ошибкой ~1 ULP (на |x| 128…256 м это 1.5e-5 м), а шаг пикселя —
    // миллиметры, поэтому нормаль из cross(ddx, ddy) дрожит на 1e-3…1e-2 ОТ КВАДА К КВАДУ. Сетка
    // считается как dot(ObjectPos·Scale, T): дрожь оси умножается на АБСОЛЮТНУЮ координату (сотни
    // ячеек). Замер (float32, реальные координаты чанка, M_PC_Brick_Yellow, 8 м): стена ±Z на
    // z = −150 — RMS сдвиг сетки 1.27 ячейки, 89 % квадов мимо; стена ±X на x = −50 — 0.105;
    // пол на y = 30 — 0.014. Отсюда «пол хорошо, стены шумят»: у стены дрожь умножается на
    // большую z, а сама дрожь больше (пиксель мельче, чем на косом полу). До 2aa оси были
    // жёсткими (x, y) — шума не было, было растяжение.
    // Лечение: компонента нормали меньше порога дрожи — РОВНО 0. Порог = 16 ULP координаты
    // на шаг пикселя, но не меньше 0.02 (1.1°) и не больше 0.15 (8.6°). У граней по осям (99 %
    // стен чанка, все полы) кадр становится точным — замер после снапа: 0.0000 ячейки на 1–15 м.
    // Наклон меньше порога рисуется с осевым кадром: стабильно, растяжение < 1 %.
    float pMag = max(abs(ObjectPos.x), max(abs(ObjectPos.y), abs(ObjectPos.z)));
    float dMin = max(min(length(ddx(ObjectPos)), length(ddy(ObjectPos))), 1e-9);
    float snapEps = clamp(16.0 * 1.1920929e-7 * pMag / dMin, 0.02, 0.15);
    n.x = (abs(n.x) < snapEps) ? 0.0 : n.x;
    n.y = (abs(n.y) < snapEps) ? 0.0 : n.y;
    n.z = (abs(n.z) < snapEps) ? 0.0 : n.z;
    n = normalize(n);   // старшая компонента >= 0.577 > 0.15 — нулевой вектор невозможен

    // Опорная ось — почти ПЕРПЕНДИКУЛЯРНАЯ грани. Прежний вариант брал
    // cross(n, up)/|cross(n, up)|: у почти горизонтальной грани эта длина равна sin(угла к
    // вертикали) и жмётся к нулю, поэтому ошибка нормали усиливалась в 1/sin раз (порог
    // 0.05 стоял на 2.9°, то есть до 20 раз). Координата кладки — сотни единиц, поэтому
    // поворот кадра даже на десяток градусов переставлял узор целиком: горизонтальные
    // грани (плиты, парапеты, полы) читались как шум. Проекция опорной оси на плоскость
    // грани имеет длину >= 0.82 при любой нормали — усиления здесь нет по построению.
    // ПОЧТИ ГОРИЗОНТАЛЬНАЯ ГРАНЬ — ОСОБЫЙ СЛУЧАЙ (шаг 2ad). У неё ОБЕ горизонтальные оси
    // лежат в плоскости, |n.x| и |n.z| почти нули, и сравнение |n.x| >= |n.z| решается не
    // формой грани, а АЗИМУТОМ её наклона: замер показал поворот ряда на 90° между
    // наклонами 8° и 10° (0,0,1) на азимутах 0–45° против (1,0,0) на 60–90°. Поэтому
    // «плоскость» определяется по длине ГОРИЗОНТАЛЬНОЙ части нормали: при |n.xz| < 0.30
    // (наклон < 17.5°) ряд всегда по X, независимо от азимута.
    float2 nh = float2(n.x, n.z);
    float hl = length(nh);
    float3 refAxis = float3(1.0, 0.0, 0.0);
    if (hl >= 0.30) refAxis = (abs(nh.x) >= abs(nh.y)) ? float3(0.0, 0.0, 1.0) : float3(1.0, 0.0, 0.0);

    float3 t = refAxis - n * dot(n, refAxis);
    float tl = length(t);
    t = (tl > 1e-4) ? t / tl : float3(1.0, 0.0, 0.0);

    if (abs(t.z) > abs(t.x)) { if (t.z < 0.0) t = -t; }
    else                     { if (t.x < 0.0) t = -t; }

    float3 b = cross(n, t);     // единичный: n и t единичные и перпендикулярны
    if (abs(b.y) >= max(abs(b.x), abs(b.z))) { if (b.y < 0.0) b = -b; }
    else if (abs(b.z) > abs(b.x))            { if (b.z < 0.0) b = -b; }
    else                                     { if (b.x < 0.0) b = -b; }

    T = t;
    B = b;
}

// ── Сетка кладки (общая для швов и тона) ─────────────────────────────────────
// Возвращает координаты в «кирпичах»: x — вдоль ряда, y — вверх по стене.
//   BrickScale  — сколько кирпичей укладывается в метр ВДОЛЬ РЯДА;
//   BrickAspect — длина кирпича к его высоте (2.2 = стандартный одинарный).
// Масштаб по Y умножается на Aspect: без этого кирпич вышел бы квадратным,
// потому что координата Y мерится той же линейкой, что и X.
//   RowOffset   — сдвиг каждого следующего ряда (0.5 = перевязка в полкирпича);
//   JointWarp   — насколько ведёт сетку. Прямых швов у кладки не бывает, и без
//                 этого параметра стена читается как обоями наклеенная.
float2 PCBrick_Grid(float3 ObjectPos, float BrickScale, float BrickAspect, float RowOffset, float JointWarp, float BrickSeed)
{
    float3 T, B;
    PCBrick_ProjAxes(ObjectPos, T, B);

    float3 p = ObjectPos * max(0.001, BrickScale) + BrickSeed;
    // проекция на плоскость ГРАНИ, а не на локальные XY (см. PCBrick_ProjAxes)
    float2 q = float2(dot(p, T), dot(p, B) * max(0.05, BrickAspect));
    if (JointWarp > 0.0001)
    {
        float2 w = float2(
            PCBrick_ValueNoise3(p * 0.6 + 5.3),
            PCBrick_ValueNoise3(p * 0.6 + 19.7)) - 0.5;
        q += w * JointWarp;
    }
    float row = floor(q.y);
    q.x += row * RowOffset;
    return q;
}

// Координаты кладки ДО сдвига рядов — для полосы пропускания: сдвиг ряда даёт скачок
// производной на границе ряда, поэтому px по сдвинутой q считать нельзя. Сид на производные не влияет.
float3 PCBrick_GridSpace(float3 ObjectPos, float BrickScale, float BrickAspect)
{
    float3 T, B;
    PCBrick_ProjAxes(ObjectPos, T, B);
    float3 p = ObjectPos * max(0.001, BrickScale);
    // оси те же, что у сетки, иначе полоса посчитает шаг пикселя не в той плоскости.
    // Третья компонента — 0: сетка строго двумерна, мерятся только её две оси.
    return float3(dot(p, T), dot(p, B) * max(0.05, BrickAspect), 0.0);
}

// ── Швы раствора ─────────────────────────────────────────────────────────────
// Шов — полоса у границы ячейки. Два шва РАЗНОЙ ширины, и это не украшательство:
// у реальной кладки шов 1 см при кирпиче 21.5 x 6.5 см даёт 0.046 доли длины,
// но 0.154 доли высоты. Одна общая ширина сделала бы либо вертикальный шов
// вдвое толще горизонтального, либо наоборот.
float PCBrick_Joints(float3 ObjectPos, float BrickScale, float BrickAspect, float RowOffset, float JointWarp, float JointWidthX, float JointWidthY, float BrickSeed)
{
    float2 q = PCBrick_Grid(ObjectPos, BrickScale, BrickAspect, RowOffset, JointWarp, BrickSeed);
    float2 f = frac(q);
    // расстояние до ближайшей границы кирпича: 0 на границе, 0.5 в центре
    float2 d = min(f, 1.0 - f);

    // Шаг пикселя в единицах кладки — ПО ОСЯМ. Берётся из несдвинутого пространства
    // (PCBrick_GridSpace): в PCBrick_Grid есть q.x += row * RowOffset, и ddx по сдвинутой q
    // дал бы скачок производной на каждой границе ряда — пиксель вышел бы шире, чем он есть.
    float3 gs = PCBrick_GridSpace(ObjectPos, BrickScale, BrickAspect);
    float2 px = max(abs(ddx(gs.xy)), abs(ddy(gs.xy)));
    float2 w0 = float2(max(0.004, JointWidthX), max(0.004, JointWidthY));

    // ШАГ 2af — РАЗМЫТИЕ БЕЗ ПОТЕРИ ПЛОЩАДИ, ПО ОСЯМ ПОРОЗНЬ (было: одна полоса
    // по ширине шва в константу, шаги 2v/2y).
    //
    // Дефект прежней схемы — не алиасинг, а его «лечение»: маска с полной
    // амплитудой растягивалась на 2 пикселя и тут же гасилась полосой
    // ratio = px / JointWidth (0.35 → 1.0) в покрытие 0.14. Ratio доходит до 1
    // уже при пиксель = ширина шва (~7 м фронтально для M_PC_Brick), хотя ПЕРИОД
    // ряда в этот момент — ещё 16-18 пикселей: стена становилась ровной по цвету,
    // а замер «ошибка 0» у константы тривиален. Кроме того ratio брался max по
    // осям: при косом взгляде одна ось (вдоль стены) сжимается первой, и полоса
    // гасила ОБЕ оси, включая разрешимые горизонтальные швы (их шаг поперёк ряда
    // от поворота камеры не меняется).
    //
    // (1) МИП-РАЗМЫТИЕ ПО ОСИ С СОХРАНЕНИЕМ ПЛОЩАДИ. Как текстура с мипом: когда
    // пиксель шире шва, линия не обязана исчезать — она становится шире и бледнее,
    // площадь под ней (0.055 / 0.09 доли периода) сохраняется. Ширина рампы
    // sqrt(w0² + px²): вплотную px << w0 — исходный шов; дальше — рампа шириной
    // в пиксель и амплитуда w0/w. Интеграл профиля (1 − smoothstep) по периоду
    // равен w0 и при амплитуде w0/w не меняется, поэтому покрытие не «раздувается»
    // (прежняя растянутая кромка давала 0.27 при истинных 0.14 на 10 м).
    // Рельеф от этого не шумит: амплитуды после шага 2z физические (шов −1.2 мм),
    // а размытая стенка шире пикселя — перепад высоты на пиксель падает с
    // дистанцией сам, без отдельной полосы на высоту.
    float2 w = sqrt(w0 * w0 + px * px);
    float2 axis = (w0 / w) * (1.0 - smoothstep(0.0, 1.0, d / w));

    // (2) ГАШЕНИЕ — ПО ПЕРИОДУ, И ПО КАЖДОЙ ОСИ СВОЁ. Период оси равен 1/px
    // (пикселей на кирпич вдоль оси); пороги общие 0.22 / 0.55 — кирпич 4.5 →
    // 1.8 пикселя вдоль этой оси. Гаснет ось к своему среднему w0 (та же площадь
    // под линией), поэтому при косом взгляде вертикальные швы могут уже размыться
    // в среднее, а горизонтальные ещё читаются — как в мип-текстуре с анизотропией.
    float2 bandAxis = 1.0 - smoothstep(PCBRICK_BAND_LO, PCBRICK_BAND_HI, px);
    axis = lerp(w0, axis, bandAxis);

    // Объединение двух полос; при обоих bandAxis = 0 даёт прежнее покрытие
    // 0.055 + 0.09 − 0.055·0.09 = 0.14, а не 0: шов — доля площади, и дальняя
    // стена обязана сходиться к своему среднему цвету, не к чистому кирпичу.
    return saturate(axis.x + axis.y - axis.x * axis.y);
}

// ── Тон кирпича ──────────────────────────────────────────────────────────────
// Величина, постоянная внутри кирпича и скачком меняющаяся на его границе.
// Именно она (а не поры) даёт «набрано из разного кирпича»: в одной стене
// всегда есть пережжённые и недожжённые кирпичи. Считается той же сеткой, что и
// швы, поэтому при совпадающих Scale/Aspect/Offset/Warp/Seed тон и его границы
// лежат в одной сетке — разъехаться они не могут.
float PCBrick_Tone(float3 ObjectPos, float BrickScale, float BrickAspect, float RowOffset, float JointWarp, float BrickSeed)
{
    float2 q = PCBrick_Grid(ObjectPos, BrickScale, BrickAspect, RowOffset, JointWarp, BrickSeed);
    float2 cell = floor(q);
    // тон постоянен внутри кирпича и скачет на его границе: кирпич мельче ~2 пикселей → среднее 0.5.
    // Порог — по РАЗРЕШЕНИЮ КИРПИЧА (PCBrick_CellBand, шаг 2af), ступень гаснет по своему периоду;
    return lerp(0.5, saturate(PCBrick_Hash13(float3(cell, BrickSeed + 11.0))),
                PCBrick_CellBand(PCBrick_GridSpace(ObjectPos, BrickScale, BrickAspect)));
}

// ── Зерно ────────────────────────────────────────────────────────────────────
// Один примитив, два масштаба: песок на лице кирпича и крупа раствора.
// GrainStretch > 1 вытягивает зерно вдоль локальной X (лицо кирпича «сдирное»,
// зерно идёт вдоль формы); у раствора зерно изотропное, там Stretch = 1.
float PCBrick_Grains(float3 ObjectPos, float GrainScale, float GrainStretch, float GrainSeed)
{
    float3 p = ObjectPos * max(0.001, GrainScale) + GrainSeed;
    p.x /= max(0.05, GrainStretch);
    return lerp(0.5, saturate(PCBrick_Fbm3(p, 2.0)), PCBrick_Band(p));
}

// ── Поры и раковины ──────────────────────────────────────────────────────────
// F1-расстояние до центра ячейки Worley: 0 в центре поры. Радиус у каждой ячейки
// свой, и часть ячеек остаётся без поры совсем — иначе поверхность читается
// ситом, а у кирпича поры редкие и разного размера.
float PCBrick_Pores(float3 ObjectPos, float PoreScale, float PoreWidth, float PoreSeed)
{
    float3 p = ObjectPos * max(0.001, PoreScale) + PoreSeed;
    float3 g = floor(p);
    float f1 = 8.0;
    float rnd = 0.0;
    [unroll]
    for (int x = -1; x <= 1; x++)
    {
        [unroll]
        for (int y = -1; y <= 1; y++)
        {
            [unroll]
            for (int z = -1; z <= 1; z++)
            {
                float3 cell = g + float3((float)x, (float)y, (float)z);
                float3 o = float3(
                    PCBrick_Hash13(cell),
                    PCBrick_Hash13(cell + 17.0),
                    PCBrick_Hash13(cell + 31.0));
                float d = length(cell + o - p);
                if (d < f1)
                {
                    f1 = d;
                    rnd = PCBrick_Hash13(cell + 53.0);
                }
            }
        }
    }
    float w = max(0.004, PoreWidth);
    float radius = w * lerp(0.35, 1.0, rnd);
    // smoothstep от 0.22: примерно треть ячеек без поры
    float exists = smoothstep(0.22, 0.42, PCBrick_Hash13(g + 71.0));
    // пора мельче пикселя → среднее покрытие ≈ 0
    return saturate(1.0 - smoothstep(radius * 0.40, radius, f1)) * exists * PCBrick_Band(p);
}

// ── Трещинки ─────────────────────────────────────────────────────────────────
// Борозда = расстояние до линии fbm. Сетка растянута по локальной Y
// (CrackStretch), поэтому трещины идут ВВЕРХ по стене — так раскалывается кладка
// при осадке. Домен-warp их изгибает, а крупный fbm решает, ГДЕ трещина
// раскрылась: сплошная сеть по всей стене читалась бы как шум. Раскрытие
// модулирует глубину, но не обрывает трещину насовсем (нижняя граница 0.35).
float PCBrick_Cracks(float3 ObjectPos, float CrackScale, float CrackStretch, float CrackWidth, float CrackWarp, float CrackSeed)
{
    float3 p = ObjectPos * max(0.001, CrackScale) + CrackSeed;
    p.y /= max(0.05, CrackStretch);
    if (CrackWarp > 0.0001)
    {
        float3 w = float3(
            PCBrick_ValueNoise3(p * 0.5 + 3.1),
            PCBrick_ValueNoise3(p * 0.5 + 17.9),
            PCBrick_ValueNoise3(p * 0.5 + 41.7)) - 0.5;
        p += w * CrackWarp;
    }
    float d = PCBrick_Groove(PCBrick_Fbm3(p, 2.0));
    float w = max(0.004, CrackWidth);
    float crack = saturate(1.0 - smoothstep(0.0, w, d));
    float opened = smoothstep(0.30, 0.80, PCBrick_Fbm3(p * 0.30 + 7.7, 2.0));
    // трещина мельче пикселя — тонкая борозда, её среднее ≈ 0
    return saturate(crack * lerp(0.35, 1.0, opened)) * PCBrick_Band(p);
}

// ── Пятно (общий примитив) ───────────────────────────────────────────────────
// fbm в 0..1 без порогов: порог ставится в графе (Smoothstep), потому что один
// и тот же рисунок используется в двух ролях с разной полярностью.
//   PatchStretch = 1  -> изотропные пятна (высолы)
//   PatchStretch > 1  -> рисунок вытянут вдоль ЛОКАЛЬНОЙ Y (грязь стекает вниз)
float PCBrick_Patch(float3 ObjectPos, float PatchScale, float PatchStretch, float PatchSeed)
{
    float3 p = ObjectPos * max(0.001, PatchScale) + PatchSeed;
    p.y /= max(0.05, PatchStretch);
    return lerp(0.5, saturate(PCBrick_Fbm3(p, 2.0)), PCBrick_Band(p));
}

// ── Обёртки CF-нод (одно-выходные, File-режим) ───────────────────────────────

void ProceduralBrickJoints_float(
    float3 ObjectPos,
    float BrickScale, float BrickAspect, float RowOffset, float JointWarp,
    float JointWidthX, float JointWidthY, float BrickSeed,
    out float Joints)
{
    Joints = PCBrick_Joints(ObjectPos, BrickScale, BrickAspect, RowOffset, JointWarp, JointWidthX, JointWidthY, BrickSeed);
}

void ProceduralBrickJoints_half(
    half3 ObjectPos,
    half BrickScale, half BrickAspect, half RowOffset, half JointWarp,
    half JointWidthX, half JointWidthY, half BrickSeed,
    out half Joints)
{
    float j;
    ProceduralBrickJoints_float(
        (float3)ObjectPos,
        (float)BrickScale, (float)BrickAspect, (float)RowOffset, (float)JointWarp,
        (float)JointWidthX, (float)JointWidthY, (float)BrickSeed, j);
    Joints = (half)j;
}

void ProceduralBrickTone_float(
    float3 ObjectPos,
    float BrickScale, float BrickAspect, float RowOffset, float JointWarp, float BrickSeed,
    out float BrickTone)
{
    BrickTone = PCBrick_Tone(ObjectPos, BrickScale, BrickAspect, RowOffset, JointWarp, BrickSeed);
}

void ProceduralBrickTone_half(
    half3 ObjectPos,
    half BrickScale, half BrickAspect, half RowOffset, half JointWarp, half BrickSeed,
    out half BrickTone)
{
    float t;
    ProceduralBrickTone_float(
        (float3)ObjectPos,
        (float)BrickScale, (float)BrickAspect, (float)RowOffset, (float)JointWarp, (float)BrickSeed, t);
    BrickTone = (half)t;
}

void ProceduralBrickGrains_float(
    float3 ObjectPos,
    float GrainScale, float GrainStretch, float GrainSeed,
    out float Grains)
{
    Grains = PCBrick_Grains(ObjectPos, GrainScale, GrainStretch, GrainSeed);
}

void ProceduralBrickGrains_half(
    half3 ObjectPos,
    half GrainScale, half GrainStretch, half GrainSeed,
    out half Grains)
{
    float g;
    ProceduralBrickGrains_float((float3)ObjectPos, (float)GrainScale, (float)GrainStretch, (float)GrainSeed, g);
    Grains = (half)g;
}

void ProceduralBrickPores_float(
    float3 ObjectPos,
    float PoreScale, float PoreWidth, float PoreSeed,
    out float Pores)
{
    Pores = PCBrick_Pores(ObjectPos, PoreScale, PoreWidth, PoreSeed);
}

void ProceduralBrickPores_half(
    half3 ObjectPos,
    half PoreScale, half PoreWidth, half PoreSeed,
    out half Pores)
{
    float v;
    ProceduralBrickPores_float((float3)ObjectPos, (float)PoreScale, (float)PoreWidth, (float)PoreSeed, v);
    Pores = (half)v;
}

void ProceduralBrickCracks_float(
    float3 ObjectPos,
    float CrackScale, float CrackStretch, float CrackWidth, float CrackWarp, float CrackSeed,
    out float Cracks)
{
    Cracks = PCBrick_Cracks(ObjectPos, CrackScale, CrackStretch, CrackWidth, CrackWarp, CrackSeed);
}

void ProceduralBrickCracks_half(
    half3 ObjectPos,
    half CrackScale, half CrackStretch, half CrackWidth, half CrackWarp, half CrackSeed,
    out half Cracks)
{
    float c;
    ProceduralBrickCracks_float(
        (float3)ObjectPos,
        (float)CrackScale, (float)CrackStretch, (float)CrackWidth, (float)CrackWarp, (float)CrackSeed, c);
    Cracks = (half)c;
}

void ProceduralBrickPatch_float(
    float3 ObjectPos,
    float PatchScale, float PatchStretch, float PatchSeed,
    out float Patch)
{
    Patch = PCBrick_Patch(ObjectPos, PatchScale, PatchStretch, PatchSeed);
}

void ProceduralBrickPatch_half(
    half3 ObjectPos,
    half PatchScale, half PatchStretch, half PatchSeed,
    out half Patch)
{
    float b;
    ProceduralBrickPatch_float((float3)ObjectPos, (float)PatchScale, (float)PatchStretch, (float)PatchSeed, b);
    Patch = (half)b;
}

#endif
