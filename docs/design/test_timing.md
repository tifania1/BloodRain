# 테스트 시간(QA-20)

2026-12-09 19시 개발 세션이 클라우드 컨테이너(2코어)에서 `dotnet test core/BloodRain.sln --logger "trx"` 로 잼. 테스트 2,436개, 벽시계 17분 38초(테스트만 16분 52초). 테스트마다 걸린 시간 합 1,047초 가운데 **978초가 하나**(`SynergyCheckTests` — 무공 칸 수만큼 고른 모든 조합을 셈. 같은 클래스의 다른 테스트는 셈한 결과를 나눠 씀).

그래서 pre-push 는 `--filter "Category!=Sim"` 로 그 클래스(`[Trait("Category", "Sim")]`)만 빼고 돈다. CI(`core-tests.yml`)는 빼지 않는다(2026-12-09 사람이 정함, decisions #84). 시뮬레이션 보고서 대조(…SimTests)는 하나에 1~6초라 빼지 않았다.

무공이 늘면 조합 수가 크게 늘어 이 테스트가 더 길어진다. CI 가 너무 길어지면 조합을 표본으로 줄이는 것을 다음에 본다.

## 오래 걸린 위 30(초)

| 초 | 테스트 |
| --- | --- |
| 978.3 | `SynergyCheckTests.조합은_무공_칸_수만큼_고른_모든_경우` |
| 6.3 | `ContactSimTests.보고서는_지금_데이터와_같다` |
| 3.1 | `ShadowSimTests.보고서는_지금_데이터로_만든_것과_같다` |
| 3.0 | `MetaPaceSimTests.조각이_둘이면_봉인석이_더_늦게_모인다` |
| 2.5 | `PastLifePowerTests.가속_보고서가_목표_곡선과_나란히_선다` |
| 2.4 | `ManuscriptSimTests.보고서가_지금_데이터와_같다` |
| 2.2 | `DocLinkTests.문서가_가리키는_Unity_에셋이_있다` |
| 1.7 | `ChronicleTests.연표_시뮬레이션_보고서가_세_몸을_다_판정한다` |
| 1.4 | `YinYangSimTests.역류는_극성에_60초_머물_때마다` |
| 1.2 | `MetaSimMoreTests.봉인석_일곱이_모이면_그_생에서_멈춘다` |
| 1.2 | `YinYangSimTests.보고서_진소운_줄이_지금_데이터와_같다` |
| 1.0 | `GreatCardTests.같은_시드는_같은_카드_뜨는_비율은_확률_가까이` |
| 0.9 | `DecisionSimTests.보고서_결론줄이_지금_데이터와_같다` |
| 0.9 | `SecretSimTests.다시_고르기가_칸_막힘을_줄이고_같은_시드는_같은_결과` |
| 0.9 | `MetaPaceSimTests.조각이_하나면_MetaSim_과_같다` |
| 0.8 | `CheonhaLandTests.두_웹_판이_땅_윤곽을_데이터에서_읽는다` |
| 0.8 | `MetaSimMoreTests.버틴_분은_첫_생_분에_앞생까지_산_연무장_레벨마다_반_분` |
| 0.7 | `MetaSimMoreTests.버티는_분은_30분을_넘지_않는다` |
| 0.7 | `PastLifePowerTests.육십분_보고서가_5분마다_60분까지_선다` |
| 0.7 | `BloodArtSimTests.보고서_표가_지금_데이터와_같다` |
| 0.7 | `WeaponShotTests.프로토타입이_숫자를_박아_두지_않는다` |
| 0.6 | `DodgeSimTests.셈한_줄은_모두_데이터_패턴이고_비율은_0에서_1` |
| 0.5 | `CheonhaGimmickTests.프로토타입_운해와_역류_파도는_gimmicks_값과_Core_박자를_따른다` |
| 0.5 | `DecisionSimTests.천하_한_생에_조정_시험이_얹힌다` |
| 0.5 | `UltimateEffectsTests.마교_몸은_오의를_쓰면_천마해체가_켜지고_세상_시간으로_꺼진다` |
| 0.5 | `DecisionSimTests.정책_인자_겹침은_예전과_같다` |
| 0.5 | `DodgeSimTests.정예_패턴도_표에_들어가고_방장_대리_범종은_걸어서_빠진다` |
| 0.5 | `SectArtsSimTests.몸_문파를_주지_않으면_소림_새_넷은_안_나온다` |
| 0.5 | `DodgeSimTests.dodge_md_는_지금_데이터로_쓴_것과_같다` |
| 0.5 | `MetaSimMoreTests.같은_씨앗이면_같은_생이_나온다` |

다시 재기: `dotnet test core/BloodRain.sln --logger "trx;LogFileName=all.trx" --results-directory /tmp/trx` 뒤 trx 의 UnitTestResult duration 을 정렬.
