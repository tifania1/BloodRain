# M4 점검표(2026-11-04)

기획서 17장 M4 얼리 액세스 준비(6/1~8/15): "화산·곤륜·십만대산과 종장, 문파 9, 엔딩 세 갈래, 메타 전체, 최적화, Steam 업적·클라우드, QA."
이 가운데 세 지역(기믹·고유 적·정예·땅의 주인), 종장, 문파 9의 마지막 셋(화산·곤륜·마교), 엔딩 세 갈래와 회귀·모드를 기획서 ↔ 데이터 ↔ Core ↔ 웹 ↔ Unity 로 맞대 본 것이다. 메타 전체·최적화·Steam·QA 는 뺐다. 칸 읽는 법은 `m3_check.md` 와 같다. 2026-11-07 웹 프로토타입 칸을 합친 한 생 판(WP-13·14) 기준으로 다시 적음(웹은 1장 프로토타입 `web/prototype/template.html` 과 천하 시안 `web/lookdev/cheonha.html` 을 따로, Unity 는 `unity_tasks.md` 에 줄이 있는지만). 2026-12-12 Unity 칸을 unity_tasks 의 끝난 항목대로 다시 적음(끝·아직 표시).

## 문파 셋(화산·곤륜·마교)

| 항목 | 기획서 | 데이터 | Core | 웹 프로토타입 | 천하 시안 | Unity |
|---|---|---|---|---|---|---|
| 몸(기혈·걸음·음양 시작·시작 무공·오의·해금) | 5장 '한눈에 보기' | cheonha.json sects `huashan`·`kunlun`·`demonic`, 마교 대표 인물 백야는 characters.json `baekya`. 같음(`CheonhaDataTests.문파_표가_데이터와_같다`) | `Rebirth`, 해금은 `Soul` 의 `boss:<지역>` | 한 생 판에 아홉 문파 몸(WP-14a·20), 땅의 주인 첫 처치로 열림(WP-13e) | 아홉 문파 몸, 땅의 주인 첫 처치로 열림 | TU-11(끝) |
| 고유 능력 | 5장(화산 치명 +10%, 곤륜 3m 안 적 10% 느려짐, 마교 기혈이 낮을수록 공격속도·회복 -50%) | traitEffect 셋(R-04b). 마교 곡선은 R-04c(2026-11-05) `lowHealthCooldownReduction` | `SectTrait`(`EnemySpeedMultiplier`·`HealingMultiplier`·`LowHealthCooldownReduction`) | 한 생 판에 아홉 다(WP-20·23) | 곤륜 적 걸음·마교 회복 절반(R-16). 화산 치명 10% 는 이 시안에 치명이 없어 안 붙음 | R-04Ua·b(끝, 11-06) |
| 마교 혈공·마공 | 5장 '마교 몸의 성장: 혈공'·마공 표 | cheonha.json sects demonic `bloodArt`, insights.json `demonicInsights` 넷 | `Progression/BloodArt.cs`, `InsightEffects`(`BloodArtTests`·`BloodArtSimTests`·`InsightEffectsTests`) | 한 생 판 마교 몸(WP-23): 진기 × 농도^지수·마공 깨달음(`DEM_INSIGHTS`) | 혈공(R4-14, 2026-11-04): 진기 × 농도^0.25·심마(더 받은 진기 150마다 음 -1)·천마해체로 복귀, 마공 깨달음 한 자리(RM-07)와 심마환영 공력. 흡혈대법은 흡혈이 천마해체에만 있어 안 붙음 | R4-13a(끝, 11-06) |
| 오의(일검·천설부·천마해체) | 5장 '오의 상세' | characters.json ultimates. 천설부·천마해체 params 있음(R-05), 일검은 숫자가 배율·관통 무한뿐이라 params 없음 | `Ultimates.HitDamage`(한 방 피해). R4-10(11-04): 천설부 얼림·강시 계열만 피해 `UltimateEffects.FreezeSeconds`·`HitDamageOn`, 천마해체 8초 `DemonDissolution`(피해 2배·흡혈 10%·초당 기혈 2%, `Life.Dissolution`), 흡혈 셈 `LifestealHeal`(`UltimateEffectsTests`) | 한 생 판에 다(WP-25, 천설부는 강시 계열만 — QA-10a 전) | 셋 다(R-16, 2026-11-04): 일검 한 줄, 천설부 화면 얼림·강시 계열 피해, 천마해체 8초 2배·흡혈·기혈 소모 | C-09a(일검)·R4-10U(천설부·천마해체) 끝 |
| 진전 | 20장 '진전 9문파' | synergies.json schools 아홉(`SynergyDataTests.기획서_20장_진전_표가_schools_와_같다`) | `Synergy`·`SynergyEffects` | 아홉 문파 인장 | 없음 | S-04(끝, 남은 것은 S-04a·b) |
| 시작 무공(낙화검우·뇌부·혈조) | 9장 | weapons.json. 낙화검우·혈조는 shot·knockback 없음(9장 '손으로 맞춘 뒤 채운다', m3_check 와 같은 사정) | `WeaponGrowth` | 셋 다(낙화검우·혈조 R-17, 뇌부 WP-18, 2026-11-06). 한 생 판에선 화산·곤륜·마교 몸의 시작 무공, 절기 모양도(WP-19) | 없음 | W-01(뇌부)·R-12Ua·b(낙화검우·혈조) 끝 |

## 세 지역

| 항목 | 기획서 | 데이터 | Core | 웹 프로토타입 | 천하 시안 | Unity |
|---|---|---|---|---|---|---|
| 자리·농도·봉인석·땅의 주인 | 7장 '지역과 혈운 농도' | cheonha.json regions 화산 2.8·곤륜 설원 3.5·십만대산 4.3(`CheonhaDataTests.지역표가_데이터와_같다`) | `Regions`, `RegionSpawns` | 한 생 판 축척 모드에 셋 다(밟은 땅 WP-13a, 땅의 주인 깨어남·봉인석 WP-13e) | 셋 다 있고 땅의 주인이 깨어남 | TU-09(끝) |
| 화산 낙석·매화 더미 | 7장 '지형 기믹 수치' | gimmicks.json `fallingRocks`·`plumHeaps`(`Gimmicks2Tests.수치_표가_데이터와_같다`) | `FallingRocksGimmick`·`PlumHeapGimmick` | 낙석(WP-13b `regionGimmicksStep`), 매화 더미(LG-05a, 2026-11-25) | 낙석(R4-11) | R4-13b(낙석)·R4-13c(매화 더미) 끝 |
| 화산 좁은 잔도 | 지역 표·7장 수치(gimmick_start_values 1-5) | gimmicks.json `cliffPath`, layout cliffSpacing | `CliffPathGimmick`(Gimmicks3Tests) | 있음(LG-05a, 2026-11-25) | 없음 | R4-13c(끝, 11-28 뒤) |
| 곤륜 눈보라·빙판·모닥불 | 7장 | gimmicks.json `blizzard`·`iceFloor`·`campfire`(같은 테스트) | `WeatherGimmick`·`IceFloorGimmick`·`CampfireGimmick` | 눈보라(WP-13b `weatherOnW`), 모닥불(WP-13b, 시안 `campfires` 글자 그대로 — 곁 회복·빙강시 감속·설무향 축소 절반), 빙판(LG-05b, 2026-11-25) | 눈보라(R4-11), 모닥불(R4-02w, 곁 회복·빙강시 감속·설무향 축소 절반. 자리는 놀이판 값 `campfireSpacing` 격자, R4-07 이 정해지면 바꿈) | R4-13b(눈보라)·R4-13c(빙판·모닥불) 끝 |
| 십만대산 혈제단·붉은 달 | 7장 | gimmicks.json `bloodAltars`·`redMoon`(같은 테스트, `붉은_달은_180초부터_3분마다_30초`) | `BloodAltarGimmick`, 붉은 달은 `WeatherGimmick` | 붉은 달(WP-13b), 혈제단(WP-13b, 2026-11-25) | 붉은 달(R4-11) | R4-13b(붉은 달)·R4-13c(혈제단) 끝 |
| 기믹을 어디에 몇 개 | 혈제단만 '네 개'. 낙석은 플레이어 둘레라 자리가 필요 없음. 나머지 자리는 R4-07(2026-11-20 '표대로', `gimmick_start_values.md` 2·3절) | gimmicks.json `layout`(cliffSpacing·plumSpacing·ice*·campfireSpacing·altarRing) | `GimmickLayout.Near`·`All` | 한 생 판이 같은 격자로 깜 | 놀이판 값 | R4-13c(끝, 11-28 뒤) |
| 고유 적 일곱(매화검귀 / 빙강시·설랑 떼·설인 / 마교도·혈영 분신·혈사자) | 6장 '지역별 고유 적'과 아래 문단 | enemies.json chapter5~7(`EliteDataTests.지역별_고유_적_표의_모든_줄에_데이터가_있고_수치가_같다`, `EnemyTableTests.지역_고유_적_행동_숫자_표가_데이터와_같다`) | `EnemyDef`, 혈영 분신은 `Mimicry`(`MimicryTests`) | 일곱 다(WP-13c `LOCAL_BEH`·`spawnLocalGroup`, 빙강시 닿으면 둔화는 2026-11-07). 그림은 자리 표시 | 일곱 다(R4-11, 혈영 분신은 시안 무공 셋을 `Mimicry` 대로 흉내) | C-02b 끝(`EnemyField`: 꽃잎 탄·얼음덩이는 `Shoot`, 빙강시 `OnHitSlow`, 설랑 `Flank`, 마교도 `spear_line` 줄, 혈사자 `charge_roar`). 혈영 분신만 R4-02Uc(11-04 다시 봄) |
| 정예 아홉 기혈·속도·피해 | 6장 '정예 수치' | enemies.json elites chapter5~7(`EliteDataTests.정예_수치_표가_데이터와_같다`) | `RegionSpawns` 차례 | 한 생 판(WP-13d, 그 땅 elites 차례). 그림은 1장 정예 | 큰 일반 적 | R4-06U(끝, 12-09) |
| 정예 아홉 패턴 | 6장 '화산·곤륜 설원·십만대산 정예 아홉' 표(2026-11-05 R4-06) | bosspatterns.json elites 스물둘 | 시간표 `BossPatterns`(cone `InCone`·blink_slam·closing_ring·clones 등), 기본 모양 다섯 `PatternShapes`(WP-64) | 한 생 판 `castPattern` 이 모양을 다 앎(WP-13d) | 없음 | R4-06U(끝, 12-09) |
| 땅의 주인 셋 시간표·수치 | 6장 땅의 주인 표·'땅의 주인 패턴 수치' | enemies.json bosses, bosspatterns.json bosses(`BossPatternsMoreTests.패턴_수치_표가_데이터와_같다`·`검혼_일섬_뒤_2초_경직이_다음_패턴_전에_끝난다`·`설무향_싸움터는_모닥불_곁에서_천천히_줄고_혁련휘_혈월은_모든_적을_강화한다`) | `BossPatterns` 시간표·2막, 혁련휘 분신은 `Mimicry`(`혈영회주_분신_값이_기획서와_같다`) | 한 생 판에 일곱 다(WP-13e, 1·2막 패턴. 그림은 원각) | R4-02w(11-04)로 패턴이 다 나옴(아래 줄). 고유 적 매화검귀 꽃잎 탄·혈영 분신 흉내는 R4-11 로 붙음(혈영회주 분신은 `mirror_clone` mimic 대로 가진 무공 모두) | R4-02Ua~c(아직, 화산부터) |
| 땅의 주인 셋 모양 판정 | 같은 표(나선 세 갈래 초당 120°·0.1초, 스물네 갈래 파마다 3.75°, 빙분신 넷 6m·진짜만 그림자·한 대에 깨짐·8초, 얼음 가시 여덟 0.12초·12m, 축소 원 20m→8m 초당 0.25m·모닥불 곁 절반, 순간이동 5m 안 네 번 0.4초, 혈월 1.3·1.2배) | 칸은 다 있음(`spiral_bullets`·`radial_burst`·`view_shrink`·`clones`·`chain_circles`·`shrinking_arena`·`blink_slam`·`empower`) | R4-02(11-04) 로 판정 함수: `SpiralShotDegrees`·`RadialBurstDegrees`·`ViewScaleAt`·`BossClones`·`ChainCircleOffset`·`InChainCircle`·`ArenaRadiusStep`·`OutsideArena`·`BlinkOffsets`·`BlinkSlamSeconds`·`EmpowerDamage`(`M4BossRulesTests`) | WP-13e 가 같은 모양을 옮김(`WebLordTests`) | R4-02w(11-04): 같은 셈을 옮김(`M4BossRulesTests.웹_천하_시안이_모든_땅의_주인_모양을_Core_와_같은_셈으로_쓴다`), 자동 조종이 피하는지 브라우저로 돌려 봄(README '천하 시안') | R4-02Ua~c 와 같이(아직) |

## 종장(봉마곡 혈지)

| 항목 | 기획서 | 데이터 | Core | 웹 프로토타입 | 천하 시안 | Unity |
|---|---|---|---|---|---|---|
| 혈영 일곱 → 세 단계 | 6장 '종장 보스' | bosspatterns.json final(`shadowHealthRatio` 0.4, shadows 일곱, stages 셋), enemies.json `danmok_hyeon` phases(`FinalStagesTests.단계_셋의_기혈이_enemies_json과_기획서와_같다`) | `Combat/FinalFight.cs`(차례·기혈·단계 시간표·진엔딩 컷 `CheckTrueEnding`, `FinalFightTests`) | 한 생 판(WP-13e): 혈영 일곱 → 세 단계, 피바다 섬 다섯(WP-17, 2026-11-25 — Core `IslandRadius`·`OnIsland` 셈). 진엔딩 조건을 채웠으면 진혈마 10% 에서 진엔딩 컷(`trueCutCheck`, Core `CheckTrueEnding` 과 같음) | R4-12(11-04): 혈영 일곱 → 혈의·혈해·진혈마를 차례로, 단계 모양은 R4-03 셈(섬 자리는 놀이판 값 `islandRing`). 진엔딩 컷은 의서·목 노인이 없어 안 남(`FinalStageRulesTests.웹_천하_시안이_종장_차례와_단계_모양을_Core_와_같은_셈으로_쓴다`) | R4-03U(아직, 먼저 R4-02Uc) |
| 단계 패턴 수치 | 6장 '단계 패턴 수치' | final stages[].set(`FinalStagesTests.단계_패턴_표가_기획서와_같다`) | 시간표는 `BossPatterns`. 피바다 섬 크기는 테스트(`피바다_섬은_90초쯤에_바닥에_닿는다`)만 셈 | 한 생 판 종장(WP-13e·17): `finalPattern` 이 맥 짚는 손 고리·역병 구름·혈우 탄막·혈영 솟음을, 차오르는 피바다는 섬 다섯을 bosspatterns.json final 값으로 | - | - |
| 단계 모양 판정 | 같은 표(맥 짚는 손 고리 9m→1.5m 초당 3.75m·폭 1.2m, 역병 구름 셋 10m 안·속도 25·12초, 섬 다섯 7m→2.5m 약 90초, 혈우 탄막 12m 안 14개 × 5파·0.6초, 혈영 솟음 10%·20초) | 칸은 다 있음(`closing_ring`·`drifting_clouds`·`shrinking_islands`·`rain_drops`·`summon_shadow`) | 고리 반경은 `ClosingRadius` 로 셈이 되고, 혈영 솟음 차례·기혈은 `FinalFight.RisingShadow`·`RisingShadowHealth`. R4-03(11-04): `InClosingRing`·`CloudDrift`·`IslandRadius`·`OnIsland`·`RainDropOffsets`(`FinalStageRulesTests`). 섬 자리만 싸움터 크기가 없어 부르는 쪽이 준다 | 한 생 판 종장(WP-13e·17): `finalPattern` 이 맥 짚는 손 고리·역병 구름·혈우 탄막·혈영 솟음을, 차오르는 피바다는 섬 다섯을 bosspatterns.json final 값으로 | - | - |
| 차오르는 피(기믹) | 7장 지역 표 '피가 차올라 안전 지대가 줄어든다'. 7장 기믹 수치 표엔 따로 없고 수치는 6장 '단계 패턴 수치' 혈해 피바다(섬 다섯 7m→2.5m 약 90초)가 맡음(2026-11-26 다시 봄) | regions 봉마곡 `rising_blood`. 수치는 종장 혈해 `rising_blood_sea` 에 있음 | `BossPatterns.IslandRadius`·`OnIsland`(R4-03) | 종장 3단계 피바다 섬(WP-17, 2026-11-25) | - | R4-03U(아직, 먼저 R4-02Uc) |

## 엔딩 세 갈래·회귀·모드

| 항목 | 기획서 | 데이터 | Core | 웹 프로토타입 | 천하 시안 | Unity |
|---|---|---|---|---|---|---|
| 회귀(봉인 엔딩 뒤) | 21장 '회귀(혈월 천하)' | cheonha.json cycle(`resets` 봉인석, `keeps`) | `Soul.Regress`·`Cycle`·`IsBloodMoon`(`SoulTests`) | 한 생 판(WP-13e 엔딩 고르기): 봉인 → 봉인석 비움·회차 +1 | R4-12(11-04): 봉인을 고르면 봉인석만 지우고 회차 +1, 첫 처치는 회차 안에서 셈(봉인석이 다시 나옴) | R4-04U(봉인 엔딩 컷 → 회귀, 아직) |
| 혈월 천하 배율 | 7장 '모드'·21장 | cycle.bloodmoon(적 기혈 1.5·속도 1.15·보상 1.5) | `LifeLog.RewardMultiplier`(`BloodmoonLifeTests.기획서_21장_회차표와_같다`) | 한 생 판(WP-13e): 기혈 ×1.5·걸음 ×1.15·은자·윤회의 기·혈정 ×1.5, 은빛 등롱·의서 | R4-12(11-04): 2회차부터 적·땅의 주인 기혈 ×1.5, 걸음 ×1.15, 윤회의 기·혈정 ×1.5(정산 줄에 보임). 의서는 없음 | C-02(끝, 적 기혈·속도에 `Life.EnemyHealthMultiplier`·`EnemySpeedMultiplier`) |
| 혈월 천하 땅의 주인 새 패턴 | 7장 '모드' 칸에 '첫 만남 대사 한 줄(새 패턴은 M5 업데이트)'. 17장 '밀릴 때 줄일 것'에 '대사 한 줄만' | 패턴은 없음(M5). 대사 한 줄은 dialogue.json lords `bloodMoon` 아홉(`docs/story/boss_cuts.md` '혈월'), 종장 단계 `bloodMoonKo` | `InnDialogue.LordMeet` → `LordEncounter.BloodMoon`·`BloodMoonKey` | 만남 줄에 붙임(`G.moon` 이면 `bloodMoonKo`) | - | DL-06b(`LordMeet` 을 아직 부르는 곳 없음, 2026-11-25 23시 봄) |
| 회차마다 고를 수 있는 엔딩 | 4장 '엔딩 세 갈래'(1회차 봉인만, 2회차 셋) | cycle `endingsFirst`·`endingsSecond` | R4-04(11-04): `Soul.EndingPending`·`EndingsOpen`·`ChooseEnding`(봉인 → 회귀, 계승 → `mode:blood_demon`, 진엔딩 → `JourneyOver`)(`EndingTests`) | 한 생 판(WP-13e): 1회차 봉인만, 2회차부터 셋, 진엔딩은 모자란 것만 흐리게 | R4-12(11-04): 봉인 뒤 정산 화면에서 고름(1회차 봉인만, 2회차 봉인·계승, 진엔딩은 조건을 못 채워 안 보임). 고르기 전엔 윤회 단추가 없음(`웹_천하_시안의_엔딩과_회귀가_Core_와_같은_규칙이다`) | R4-04U, DL-10b |
| 진엔딩 조건 | 4장(의서 일곱 권, 목 노인 대화 끝까지, 서로 다른 문파 4곳 이상으로 종장), 10장 화폐 표 '7권' | `trueEndingDistinctSects` 4, `trueEndingManuscripts` 7(R4-04) | `Soul.TrueEndingMet(목 노인 대화)`(R4-04). 목 노인 대화 끝까지는 `Soul.MokTalkDone`(본 의서 줄 수) | 한 생 판 `trueEndingLack`·`mokTalkDone`·`trueCutCheck`(모자란 것만 흐리게, 채웠으면 진혈마 10% 에서 컷) | - | R4-04U |
| 의서가 나오는 확률 | 4장·7장·10장 '낮은 확률' | chapters.json 은빛 등롱(15~17분 하나, 17~19분 0.5), cheonha.json cycle.bloodmoon `manuscriptChance` 0.15 | `LifeLog.FindManuscript`·`BreakSilverLantern`(혈월 천하에서만 셈) | 한 생 판 은빛 등롱(혈월 천하에서만, 화면 대각선 0.28 — 2026-11-07 `drops.lanternSpawn`) | - | QA-02U(끝, 11-07) |
| 일일 도전·보스 연전 열림 | 7장 '모드'(일일 도전 봉인석 3개, 보스 연전 봉인 엔딩) | cheonha.json `modes`(R4-05) | `Meta/Modes`(`ModesTests`). 일일 도전 시드·몸·한 생 난수 `Meta/DailyChallenge`(DD-01, 11-07, 혼에 안 남김 WP-37). 보스 연전 `Meta/BossRush`(WP-38, 11-20) | 일일 도전(MO-01, 2026-11-25 — 침방 단추, Core 와 같은 시드, 혼 되돌림. DD-02·03 2026-11-26 — 몸이 Core `Body` 와 같고 사건 일정이 그날 고정). 보스 연전(MO-02, 같은 날 — 현경·Lv8, 주인 일곱 차례, 잡몹 없음, 가장 빠른 시간만 혼에) | R4-12(11-04): 생을 마칠 때·엔딩을 고를 때 열림을 셈해 정산 화면에 '모드 열림'. 모드 자체는 없음 | R4-05U(끝, 11-05 모드 고르기 `ModePicker`) |

## 걸리는 것

- ~~**땅의 주인 셋의 모양 판정이 Core 에 없다.**~~ → 2026-11-04 R4-02 로 Core 에 넣음(웹 R4-02w, Unity R4-02U). 수치는 6장과 bosspatterns.json 에 다 있다. 꽃잎 나선 방향, 스물네 갈래 엇갈림, 빙분신 자리와 진짜 하나, 얼음 가시 차례 자리와 시각, 줄어드는 싸움터 반경(모닥불 곁 절반), 순간이동 네 자리, 혈월 배율. 당소혜·마천패·혈허진인 때(R-11)처럼 `Combat/BossPatterns.cs` 에 더하면 웹·Unity 가 같은 셈을 쓴다 → R4-02
- ~~**종장 단계 모양 판정이 덜 있다.**~~ → 2026-11-04 R4-03 로 Core 에 넣음(섬 자리는 R4-07). 피바다 섬 다섯의 자리와 반경, 섬 위에 서 있는지, 역병 구름 위치, 혈우 핏방울 자리. 수치는 6장 표에 있다 → R4-03
- ~~**엔딩을 고른 뒤가 없다.**~~ → 2026-11-04 R4-04 로 Core 에 넣음. `Soul.Endings` 는 고를 수 있는 목록만 준다. 봉인은 `Regress`, 계승은 혈마 모드 해금 기록, 진엔딩은 환혼·회귀를 닫는 기록이 필요하다. 진엔딩 조건 셋을 묶는 판정도 없고 의서 일곱 권은 데이터 칸이 없다 → R4-04. 목 노인 대화를 '끝까지' 본 것이 무엇인지는 대사 줄기가 없어 정하지 못한다(사람 결정 R4-08)
- ~~**모드 열림 조건이 데이터에 없다.**~~ → 2026-11-04 R4-05. 일일 도전(봉인석 3개)·보스 연전(봉인 엔딩) → R4-05. 일일 도전 시드 규칙·리더보드는 Steam 몫이라 뺀다
- ~~**정예 아홉 패턴 수치가 없다.** 기획서가 '아직'이라 적었다.~~ → 2026-11-05 R4-06 이 R-01 과 같은 방식으로 정함(6장 표, 데이터, 테스트, unity_tasks R4-06U). 웹은 합친 한 생 판이 패턴 모양을 다 앎(WP-13d), 천하 시안엔 안 붙음(WP-16 에서 줄일 차례)
- ~~**잔도 수치가 없다.** 7장이 '아직'이라 적었다. 매화 더미·모닥불을 몇 개 어디에 놓는지도 없다(M3 의 R-10 과 같은 사정) → 사람 결정 R4-07~~ → gimmicks.json `cliffPath`·`plumHeaps`·`campfire` 값과 `layout` 의 cliffSpacing·plumSpacing·campfireSpacing(R4-07, 2026-11-20 '표대로')(2026-11-25 확인)
- ~~**의서 확률과 목 노인 진엔딩 대화가 없다** → 사람 결정 R4-08~~ → R4-08(2026-11-05 사람이 추천대로, 같은 날 끝) 의서 줄 일곱·확률, 웹 한 생 판에도(WP-13e)(2026-11-07 확인)
- 혈월 천하 땅의 주인 새 패턴은 기획서에 말만 있다. 17장이 밀리면 '대사 한 줄만'으로 줄인다고 했으니 얼리 액세스 뒤로 미뤄도 된다 → 사람 결정 R4-09
- 7장 지형 기믹 수치 문단이 '차오르는 피는 아직 수치가 없다'고 적었는데, 종장 혈해의 차오르는 피바다(6장 단계 패턴 표)가 같은 것이다. 7장 문장을 고쳤다(2026-11-04)
- ~~웹 천하 시안은 화산·곤륜·십만대산의 기믹·고유 적·정예가 없고, 세 땅의 주인 패턴은 절반쯤 건너뛰며, 종장은 단목현 하나뿐이다.~~ → 2026-11-04 R4-02w(세 땅의 주인 패턴)·R4-11(낙석·눈보라·붉은 달·모닥불, 고유 적 일곱)·R4-12(종장 세 단계·엔딩·회귀)로 붙음. 남은 것은 매화 더미·빙판·혈제단(R4-07 뒤). 정예 아홉 패턴은 R4-06(2026-11-05) 뒤 합친 프로토타입 한 생 판이 그 땅 정예 표로 돌림(모양 다 앎, 2026-11-09 확인). 1장 프로토타입은 숭산만이다
- ~~Unity 는 세 지역 기믹, 고유 적 일곱 행동, M4 땅의 주인 셋, 종장, 엔딩·회귀 화면 모두 unity_tasks 에 줄이 없다.~~ → 2026-11-04 줄이 생김: 기믹 R4-13b, 고유 적 행동은 C-02b(끝, 혈영 분신만 R4-02Uc), 땅의 주인 R4-02Ua~c, 종장 R4-03U, 엔딩·회귀 R4-04U, 모드 R4-05U, 마교 R4-13a. 정예 아홉은 패턴(R4-06)이 정해진 뒤

## 이미 맞는 것

- 문파 셋 몸·해금·고유 능력(마교 곡선 빼고)·혈공·마공·진전, 지역 표, 기믹 일곱(낙석·매화 더미·눈보라·빙판·모닥불·혈제단·붉은 달) 수치, 고유 적 일곱, 정예 아홉 기혈·속도·피해, 땅의 주인 셋 시간표, 종장 차례·단계 기혈·단계 패턴 수치, 혈마의 그림자, 혈월 천하 배율은 위 칸에 적은 테스트가 기획서 표와 데이터를 맞춰 본다. 숫자가 서로 다른 곳은 찾지 못했다
