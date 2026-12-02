#nullable enable
// 한 판에서 가진 무공·심법과 레벨. 레벨업 선택지와 절기 진화 판정이 여기서 나온다.
using System;
using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Data;
using BloodRain.Core.Progression;

namespace BloodRain.Core.Build
{
    public enum OfferKind { NewWeapon, UpgradeWeapon, NewPassive, UpgradePassive, Fallback }

    public readonly struct Offer
    {
        public readonly OfferKind Kind;
        public readonly string Id;
        /// <summary>이 카드로 오르는 레벨 수. 0·1 은 보통 카드(1), 2 는 금빛 대오(大悟) 카드(기획서 8장, GU-02).</summary>
        readonly int _levels;
        public Offer(OfferKind kind, string id) { Kind = kind; Id = id; _levels = 1; }
        public Offer(OfferKind kind, string id, int levels) { Kind = kind; Id = id; _levels = levels < 1 ? 1 : levels; }
        public int Levels => _levels < 1 ? 1 : _levels;
        /// <summary>금빛 대오 카드(한 번에 2레벨 이상).</summary>
        public bool Great => Levels > 1;
        public Offer AsGreat(int levels) => new Offer(Kind, Id, levels);
        public override string ToString() => Great ? $"{Kind}:{Id}+{Levels}" : $"{Kind}:{Id}";
    }

    /// <summary>금빛 돈오(頓悟) 카드 한 장(기획서 20장 '돈오', GU-01). 레벨업 선택과 따로 뜨고 집어야 연환이 켜진다.
    /// Grand 면 이미 깨친 연환이 대성(大成)으로 한 번 더 깨인다(효과 값 doneoGrandMultiplier 배).</summary>
    public readonly struct DoneoCard
    {
        public readonly LinkDef Link;
        public readonly bool Grand;
        public DoneoCard(LinkDef link, bool grand) { Link = link; Grand = grand; }
        public override string ToString() => Grand ? $"Doneo:{Link.Id}+grand" : $"Doneo:{Link.Id}";
    }

    public sealed class Loadout
    {
        readonly GameData _data;
        readonly Dictionary<string, int> _weapons = new Dictionary<string, int>();
        readonly Dictionary<string, int> _passives = new Dictionary<string, int>();
        readonly HashSet<string> _evolved = new HashSet<string>();
        readonly HashSet<string> _banished = new HashSet<string>();
        readonly HashSet<string> _links = new HashSet<string>();
        readonly HashSet<string> _grandLinks = new HashSet<string>();
        readonly List<string> _pickOrder = new List<string>();

        public int WeaponSlots { get; private set; }
        public int PassiveSlots { get; private set; }
        public YinYangGauge Gauge { get; }

        public IReadOnlyDictionary<string, int> Weapons => _weapons;
        public IReadOnlyDictionary<string, int> Passives => _passives;
        public IReadOnlyCollection<string> Evolved => _evolved;
        /// <summary>돈오 카드를 집어 켠 연환 id. Synergy.Compute 는 이 안의 연환만 켠다.</summary>
        public IReadOnlyCollection<string> AwakenedLinks => _links;
        /// <summary>대성까지 깨친 연환 id.</summary>
        public IReadOnlyCollection<string> GrandLinks => _grandLinks;
        /// <summary>이번 생에 고른 차례(구결 걸음, Gugyeol.Step). 시작 무공은 안 든다. 생이 끝나면 혼이 문파마다 남긴다.</summary>
        public IReadOnlyList<string> PickOrder => _pickOrder;

        // ── 초식 갈래(GU-05, 기획서 9장 '초식 갈래') ──
        readonly Dictionary<string, string> _branches = new Dictionary<string, string>();
        /// <summary>고른 초식 갈래(무공 id → option id). 한 번 고르면 그 생 끝까지 그대로.</summary>
        public IReadOnlyDictionary<string, string> Branches => _branches;

        // 둘째 초식(나)이 열렸나(기획서 10장 무공 성취 — 소성이 둘째 초식을 연다). Life 가 혼의 성취로 놓는다. 안 놓으면(시뮬레이터·Loadout 만 쓰는 테스트) 다 열림
        Func<string, bool>? _branchUnlocked;
        /// <summary>둘째 초식을 여는 판정을 놓는다(Life 가 `Soul.MasteryStage(id) >= 1` 로. F2 시험 메뉴는 `_ => true` 로 다 열 수 있음).</summary>
        public void SetBranchUnlock(Func<string, bool> unlocked) => _branchUnlocked = unlocked;
        /// <summary>그 무공의 둘째 초식(나)이 열렸나. 닫혀 있으면 갈래 카드가 안 뜨고 지금 초식(가) 그대로 간다.</summary>
        public bool BranchUnlocked(string weaponId) => _branchUnlocked?.Invoke(weaponId) ?? true;

        /// <summary>그 무공이 갈래 레벨에 닿았는데 아직 안 골랐나(레벨업 뒤 갈래 카드 둘을 띄울 때). 둘째 초식이 안 열린 무공은 false.</summary>
        public bool NeedsBranch(string weaponId) =>
            _weapons.TryGetValue(weaponId, out var lv) && _data.Weapon(weaponId).Branches is WeaponBranches b
            && b.Options.Count >= 2 && lv >= b.Level && !_branches.ContainsKey(weaponId) && BranchUnlocked(weaponId);

        /// <summary>갈래 카드 둘을 띄워야 할 무공(칸 순서로 첫째). 없으면 null. 레벨업을 하나 받을 때마다(Apply 뒤) 본다 — 대오 카드로 Lv6→8 을 건너뛰어도 뜬다.</summary>
        public string? PendingBranch() => _weapons.Keys.FirstOrDefault(NeedsBranch);

        /// <summary>그 무공의 갈래 카드 둘(가·나). 이름·설명은 strings `weapons.&lt;id&gt;.branches.options.&lt;option&gt;.name`. 갈래가 없으면 빈 목록.</summary>
        public IReadOnlyList<WeaponBranchDef> BranchOptions(string weaponId) =>
            (IReadOnlyList<WeaponBranchDef>?)_data.Weapon(weaponId).Branches?.Options ?? Array.Empty<WeaponBranchDef>();

        /// <summary>갈래를 고른다. 갈래가 없는 무공·없는 option·이미 고른 무공이면 예외.</summary>
        public void ChooseBranch(string weaponId, string optionId)
        {
            var b = _data.Weapon(weaponId).Branches ?? throw new InvalidOperationException($"갈래가 없는 무공입니다: {weaponId}");
            if (b.Options.All(o => o.Id != optionId)) throw new ArgumentException($"{weaponId} 에 없는 갈래입니다: {optionId}");
            if (_branches.ContainsKey(weaponId)) throw new InvalidOperationException($"이미 갈래를 골랐습니다: {weaponId}");
            if (b.Options[0].Id != optionId && !BranchUnlocked(weaponId)) throw new InvalidOperationException($"둘째 초식이 아직 안 열렸습니다(소성 전): {weaponId}");
            _branches[weaponId] = optionId;
        }

        /// <summary>생 도중 저장을 되돌릴 때(Life.Restore). 저장 때 고른 갈래를 잠금과 상관없이 그대로 놓는다. 없는 갈래는 버린다.</summary>
        internal void RestoreBranch(string weaponId, string optionId)
        {
            if (_data.Weapon(weaponId).Branches is WeaponBranches b && b.Options.Any(o => o.Id == optionId)) _branches[weaponId] = optionId;
        }

        /// <summary>덮어쓸 갈래(나). 안 골랐거나 가(첫째)를 골랐거나 아직 갈래 레벨 전이면 null — 판정은 지금 그대로.</summary>
        public WeaponBranchDef? BranchOverride(string weaponId)
        {
            if (!_branches.TryGetValue(weaponId, out var id)) return null;
            var b = _data.Weapon(weaponId).Branches!;
            if (!_weapons.TryGetValue(weaponId, out var lv) || lv < b.Level || b.Options[0].Id == id) return null;
            return b.Options.First(o => o.Id == id);
        }

        /// <summary>생 도중 저장을 되돌릴 때(Life.Restore) 고른 차례를 저장 값으로 놓는다.</summary>
        internal void RestorePickOrder(IEnumerable<string> steps) { _pickOrder.Clear(); _pickOrder.AddRange(steps); }

        // ── 합격 절기(GU-08, 기획서 9장 '합격 절기', design/hapgyeok.md) ──
        readonly List<string> _fusions = new List<string>();
        Func<FusionDef, bool>? _fusionUnlocked;
        /// <summary>합친 합격 절기 id(합친 차례). 하나마다 무공 칸 하나가 빈다.</summary>
        public IReadOnlyList<string> Fusions => _fusions;
        /// <summary>합격 절기가 열렸나를 놓는다(Life 가 `Soul.FusionUnlocked` 로). 안 놓으면(시뮬레이터·Loadout 만 쓰는 테스트) 하나도 안 열림.</summary>
        public void SetFusionUnlock(Func<FusionDef, bool> unlocked) => _fusionUnlocked = unlocked;
        /// <summary>칸을 차지한 무공 수. 합친 두 절기는 칸 하나로 센다.</summary>
        public int UsedWeaponSlots => _weapons.Count - _fusions.Count;
        /// <summary>새 무공을 받을 칸이 남았나.</summary>
        public bool HasFreeWeaponSlot => UsedWeaponSlots < WeaponSlots;

        string? EvolutionWeapon(string evolutionId) => _data.Evolutions.FirstOrDefault(e => e.Id == evolutionId)?.Weapon;

        /// <summary>그 무공이 든 합격 절기(합쳤을 때만). 피해는 두 절기 합 × PowerMul 로 센다(Unity WeaponRunner 몫).</summary>
        public FusionDef? FusionOf(string weaponId) =>
            _data.Fusions.FirstOrDefault(f => _fusions.Contains(f.Id) && f.From.Any(e => EvolutionWeapon(e) == weaponId));

        /// <summary>지금 합칠 수 있는 합격 절기(데이터 순서로 첫째). 두 절기를 이번 생에 모두 깨웠고, 혼이 열었고, 아직 안 합쳤을 때. 없으면 null.</summary>
        public FusionDef? FusionReady()
        {
            if (_fusionUnlocked == null) return null;
            foreach (var f in _data.Fusions)
            {
                if (_fusions.Contains(f.Id) || f.From.Count == 0) continue;
                if (!f.From.All(e => EvolutionWeapon(e) is string w && _evolved.Contains(w) && _weapons.ContainsKey(w))) continue;
                if (_fusionUnlocked(f)) return f;
            }
            return null;
        }

        /// <summary>두 절기를 합친다(혈정 보갑을 열 때, Chest.Open). 무공 칸 하나가 빈다. 이미 합쳤거나 두 절기가 없으면 예외.</summary>
        public void Fuse(FusionDef f)
        {
            if (_fusions.Contains(f.Id)) throw new InvalidOperationException($"이미 합친 합격 절기입니다: {f.Id}");
            if (!f.From.All(e => EvolutionWeapon(e) is string w && _evolved.Contains(w) && _weapons.ContainsKey(w)))
                throw new InvalidOperationException($"두 절기를 다 가져야 합칩니다: {f.Id}");
            _fusions.Add(f.Id);
        }

        /// <summary>생 도중 저장을 되돌릴 때(Life.Restore). 잠금은 다시 보지 않고, 두 절기가 없으면 버린다.</summary>
        internal void RestoreFusion(string fusionId)
        {
            var f = _data.Fusions.FirstOrDefault(x => x.Id == fusionId);
            if (f == null || _fusions.Contains(f.Id)) return;
            if (f.From.All(e => EvolutionWeapon(e) is string w && _evolved.Contains(w) && _weapons.ContainsKey(w))) _fusions.Add(f.Id);
        }

        public Loadout(GameData data, CharacterDef character)
        {
            _data = data;
            WeaponSlots = data.Balance.Slots.Weapons;
            PassiveSlots = data.Balance.Slots.Passives;
            Gauge = new YinYangGauge(data.Balance.Yinyang, character.YinyangStart, character.HarmonyRange);
            _weapons[character.StartWeapon] = 1;
        }

        /// <summary>무공 성취 대성(GU-06): 시작 무공을 그 레벨로 놓고 생을 시작한다. 시작 상태라 음양은 움직이지 않고 고른 차례에도 안 든다.</summary>
        internal void StartWeaponAt(string weaponId, int level)
        {
            if (!_weapons.TryGetValue(weaponId, out var now)) throw new InvalidOperationException($"가진 무공이 아닙니다: {weaponId}");
            _weapons[weaponId] = Math.Max(now, Math.Min(level, WeaponMax));
        }

        int WeaponMax => _data.Balance.Levels.WeaponMax;
        int PassiveMax => _data.Balance.Levels.PassiveMax;

        /// <summary>초절정 돌파 보상: 무공 또는 심법 7칸째.</summary>
        public void AddExtraSlot(bool weapon) { if (weapon) WeaponSlots++; else PassiveSlots++; }

        /// <summary>파기: 이번 판에서 영영 제외.</summary>
        public void Banish(string id) => _banished.Add(id);

        /// <summary>가진 무공 하나를 이번 판에서 버린다(검총). 칸에서 빼고 절기 표시도 지우고 다시 안 나오게 파기한다.
        /// 버린 무공의 레벨을 돌려준다. 가진 무공이 아니거나 마지막 하나면 예외.</summary>
        public int RemoveWeapon(string id)
        {
            if (!_weapons.TryGetValue(id, out var level)) throw new InvalidOperationException($"가진 무공이 아닙니다: {id}");
            if (_weapons.Count <= 1) throw new InvalidOperationException("마지막 무공은 버릴 수 없습니다");
            var fused = FusionOf(id);
            if (fused != null) _fusions.Remove(fused.Id);   // 합친 절기의 한쪽을 버리면 합격도 풀린다
            _weapons.Remove(id);
            _evolved.Remove(id);
            _banished.Add(id);
            return level;
        }

        public void Apply(Offer offer)
        {
            switch (offer.Kind)
            {
                case OfferKind.NewWeapon:
                    if (_weapons.ContainsKey(offer.Id)) throw new InvalidOperationException($"이미 가진 무공입니다: {offer.Id}");
                    if (!HasFreeWeaponSlot) throw new InvalidOperationException("무공 칸이 가득 찼습니다");
                    _weapons[offer.Id] = 1;
                    Gauge.OnWeaponLevelUp(_data.Weapon(offer.Id));
                    break;
                case OfferKind.UpgradeWeapon:
                    if (_weapons[offer.Id] >= WeaponMax) throw new InvalidOperationException("이미 최고 단계입니다");
                    // 대오 카드는 레벨마다 한 번씩 올린다(음양도 레벨마다 움직임). 최고 단계에서 멈춘다.
                    for (int n = 0; n < offer.Levels && _weapons[offer.Id] < WeaponMax; n++)
                    {
                        _weapons[offer.Id]++;
                        Gauge.OnWeaponLevelUp(_data.Weapon(offer.Id));
                    }
                    break;
                case OfferKind.NewPassive:
                    if (_passives.ContainsKey(offer.Id)) throw new InvalidOperationException($"이미 가진 심법입니다: {offer.Id}");
                    if (_passives.Count >= PassiveSlots) throw new InvalidOperationException("심법 칸이 가득 찼습니다");
                    _passives[offer.Id] = 1;
                    Gauge.OnPassiveLevelUp(_data.Passive(offer.Id));
                    break;
                case OfferKind.UpgradePassive:
                    if (_passives[offer.Id] >= PassiveMax) throw new InvalidOperationException("이미 최고 단계입니다");
                    for (int n = 0; n < offer.Levels && _passives[offer.Id] < PassiveMax; n++)
                    {
                        _passives[offer.Id]++;
                        Gauge.OnPassiveLevelUp(_data.Passive(offer.Id));
                    }
                    break;
                case OfferKind.Fallback:
                    break;
            }
            var step = Gugyeol.Step(offer);
            if (step != null) _pickOrder.Add(step);
        }

        /// <summary>지금 고를 수 있는 모든 선택지(무작위 추첨 전 후보).</summary>
        public List<Offer> Candidates(ISet<string> unlocked)
        {
            var list = new List<Offer>();
            foreach (var kv in _weapons)
                if (kv.Value < WeaponMax && !_evolved.Contains(kv.Key)) list.Add(new Offer(OfferKind.UpgradeWeapon, kv.Key));
            foreach (var kv in _passives)
                if (kv.Value < PassiveMax) list.Add(new Offer(OfferKind.UpgradePassive, kv.Key));
            if (HasFreeWeaponSlot)
                foreach (var w in _data.Weapons)
                    if (!_weapons.ContainsKey(w.Id) && !_banished.Contains(w.Id) && unlocked.Contains(w.Id))
                        list.Add(new Offer(OfferKind.NewWeapon, w.Id));
            if (_passives.Count < PassiveSlots)
                foreach (var p in _data.Passives)
                    if (!_passives.ContainsKey(p.Id) && !_banished.Contains(p.Id))
                        list.Add(new Offer(OfferKind.NewPassive, p.Id));
            return list;
        }

        /// <summary>레벨업 선택지 3개(기연이 높으면 4개). 고를 것이 없으면 은자·음식(Fallback).
        /// 뽑힌 것이 모두 새 무공이면 은자·음식을 한 장 더 붙인다(levelUp.fallbackWhenAllNewWeapons).</summary>
        /// <param name="knownLinks">장경각 도감에 오른 연환 id(지난 생들에서 깨친 것, Soul.Codex 의 link: 쪽). 그 연환의 짝 무공 카드는
        /// knownLinkWeight 배로 잘 뜬다(기획서 20장 '돈오'). null 이거나 가중치가 붙는 카드가 없으면 보통 추첨(난수 순서도 같다).</param>
        /// <param name="gear">이번 생 병기 칸. 등급 offerWeight(명병부터 ×1.5, gear.json)를 그 문파 무공·심법 카드에 곱한다(기획서 8장 '문파 병기와 6단'). null 이면 그대로.</param>
        /// <param name="forceStep">구결이 켜진 동안 다음 걸음(GugyeolPlayer.Next, GU-11o1 2026-11-20 추천대로 — decisions #66). 그 걸음이 지금 고를 수 있는
        /// 카드면(후보에 있으면) 뽑힌 카드에 없을 때 맨 끝 카드(은자·음식이 아닌 것)를 그 카드로 바꾼다. 카드 수·대오 확률은 그대로.
        /// 고를 수 없으면(칸이 참·최고 단계·파기) 바꾸지 않고, 구결은 Pick 에서 멈춘다.</param>
        /// <param name="bodySect">이번 생 몸의 문파 id. 그 문파(synergies schools)의 새 무공·새 심법 카드에 levelUp.sectArtWeight 를 곱한다(WS-02 ③). null 이면 그대로.</param>
        /// <param name="forceSect">혜공의 염주(GU-07, Life.KeepsakeSect). 뽑힌 카드에 그 문파 무공·심법(새 것이든 올리는 것이든)이 없으면
        /// 맨 끝 카드(은자·음식·구결 카드가 아닌 것)를 그 문파 후보 하나로 바꾼다. 후보가 없으면 그대로. null 이면 난수도 더 쓰지 않는다.</param>
        public List<Offer> RollLevelUp(Random rng, float luck, ISet<string> unlocked, IReadOnlyCollection<string>? knownLinks = null, string? forceStep = null, GearSlot? gear = null, string? bodySect = null, string? forceSect = null)
        {
            var rule = _data.Balance.LevelUp;
            int count = rule.BaseChoices;
            if (count < rule.MaxChoices && rng.NextDouble() < Math.Min(1.0, luck / rule.LuckForFourthChoice)) count++;

            var pool = Candidates(unlocked);
            var weights = pool.Select(o => KnownLinkWeight(o, knownLinks) * Gear.OfferWeight(_data, gear, o.Id) * SectArtWeight(o, bodySect)).ToList();
            bool weighted = weights.Any(w => w != 1.0);
            var result = new List<Offer>();
            while (result.Count < count && pool.Count > 0)
            {
                int i = weighted ? WeightedIndex(rng, weights) : rng.Next(pool.Count);
                result.Add(pool[i]);
                pool.RemoveAt(i);
                weights.RemoveAt(i);
            }
            // 은자·음식을 붙일지는 구결 카드로 바꾸기 전 뽑힌 대로 정한다(카드 수가 구결 때문에 달라지지 않게)
            bool fallback = result.Count == 0 || (rule.FallbackWhenAllNewWeapons && result.All(o => o.Kind == OfferKind.NewWeapon));
            if (forceStep != null && result.All(o => Gugyeol.Step(o) != forceStep))
            {
                var can = Candidates(unlocked);
                int wi = can.FindIndex(o => Gugyeol.Step(o) == forceStep);
                if (wi >= 0)
                {
                    int at = result.FindLastIndex(o => o.Kind != OfferKind.Fallback);
                    if (at < 0) result.Add(can[wi]); else result[at] = can[wi];
                }
            }
            if (forceSect != null) ForceSectCard(result, unlocked, forceSect, forceStep, rng);
            if (fallback) result.Add(new Offer(OfferKind.Fallback, "silver_or_food"));
            MarkGreat(result, rng, luck);
            return result;
        }

        void ForceSectCard(List<Offer> result, ISet<string> unlocked, string sect, string? forceStep, Random rng)
        {
            var school = _data.Synergies.Schools.FirstOrDefault(s => s.Id == sect);
            if (school == null || result.Any(o => o.Kind != OfferKind.Fallback && school.Members.Contains(o.Id))) return;
            var can = Candidates(unlocked).Where(o => o.Kind != OfferKind.Fallback && school.Members.Contains(o.Id)).ToList();
            if (can.Count == 0) return;
            var pick = can[rng.Next(can.Count)];
            int at = result.FindLastIndex(o => o.Kind != OfferKind.Fallback && (forceStep == null || Gugyeol.Step(o) != forceStep));
            if (at < 0) result.Add(pick); else result[at] = pick;
        }

        /// <summary>몸의 문파 무공·심법 새 카드면 levelUp.sectArtWeight, 아니면 1(WS-02 ③). 단계 올리기 카드는 이미 쥔 것이라 그대로.</summary>
        public double SectArtWeight(Offer offer, string? bodySect)
        {
            if (bodySect == null || (offer.Kind != OfferKind.NewWeapon && offer.Kind != OfferKind.NewPassive)) return 1.0;
            var school = _data.Synergies.Schools.FirstOrDefault(s => s.Id == bodySect);
            return school != null && school.Members.Contains(offer.Id) ? _data.Balance.LevelUp.SectArtWeight : 1.0;
        }

        /// <summary>이 카드의 추첨 가중치: 무공 카드이고, 도감에 오른 연환 중 짝 무공을 가졌고 아직 안 깨친 것이 있으면 knownLinkWeight.</summary>
        public double KnownLinkWeight(Offer offer, IReadOnlyCollection<string>? knownLinks)
        {
            if (knownLinks == null || knownLinks.Count == 0) return 1.0;
            if (offer.Kind != OfferKind.NewWeapon && offer.Kind != OfferKind.UpgradeWeapon) return 1.0;
            double w = _data.Balance.LevelUp.KnownLinkWeight;
            if (w <= 0 || w == 1.0) return 1.0;
            foreach (var l in _data.Synergies.Links)
            {
                if (_links.Contains(l.Id) || !knownLinks.Contains(l.Id)) continue;
                var partner = l.Partner(offer.Id);
                if (partner != null && _weapons.ContainsKey(partner)) return w;
            }
            return 1.0;
        }

        static int WeightedIndex(Random rng, List<double> weights)
        {
            double total = weights.Sum(), r = rng.NextDouble() * total;
            for (int i = 0; i < weights.Count; i++)
            {
                r -= weights[i];
                if (r < 0) return i;
            }
            return weights.Count - 1;
        }

        /// <summary>대오 확률: levelUp.greatChance + 기연 × greatChancePerLuck(1 을 넘지 않음).</summary>
        public float GreatChance(float luck)
        {
            var rule = _data.Balance.LevelUp;
            return (float)Math.Max(0.0, Math.Min(1.0, rule.GreatChance + Math.Max(0f, luck) * rule.GreatChancePerLuck));
        }

        /// <summary>대오 카드가 될 수 있는 카드: 가진 것 강화이고 남은 단계가 greatLevels 이상. 새 무공·심법, 은자·음식은 안 된다.</summary>
        public bool CanBeGreat(Offer offer)
        {
            int need = _data.Balance.LevelUp.GreatLevels;
            if (need < 2) return false;
            switch (offer.Kind)
            {
                case OfferKind.UpgradeWeapon: return _weapons.TryGetValue(offer.Id, out var w) && WeaponMax - w >= need;
                case OfferKind.UpgradePassive: return _passives.TryGetValue(offer.Id, out var p) && PassiveMax - p >= need;
                default: return false;
            }
        }

        /// <summary>뽑힌 카드마다 대오 판정(기획서 8장 '대오 카드'). 확률이 0 이면 난수를 쓰지 않는다.</summary>
        void MarkGreat(List<Offer> offers, Random rng, float luck)
        {
            float chance = GreatChance(luck);
            if (chance <= 0f) return;
            int levels = _data.Balance.LevelUp.GreatLevels;
            for (int i = 0; i < offers.Count; i++)
                if (CanBeGreat(offers[i]) && rng.NextDouble() < chance) offers[i] = offers[i].AsGreat(levels);
        }

        /// <summary>흐름의 첫 레벨업(chapters.json firstLevelUpChoices, 서장 1). 새 무공 카드만 그 수만큼, 은자·음식은 붙이지 않는다.
        /// 0 이거나 새 무공이 없으면 보통 레벨업(RollLevelUp).</summary>
        public List<Offer> RollFirstLevelUp(Random rng, float luck, ISet<string> unlocked, ChapterDef chapter)
        {
            int n = chapter.FirstLevelUpChoices;
            if (n <= 0) return RollLevelUp(rng, luck, unlocked);
            var pool = Candidates(unlocked).Where(o => o.Kind == OfferKind.NewWeapon).ToList();
            if (pool.Count == 0) return RollLevelUp(rng, luck, unlocked);
            var result = new List<Offer>();
            while (result.Count < n && pool.Count > 0)
            {
                int i = rng.Next(pool.Count);
                result.Add(pool[i]);
                pool.RemoveAt(i);
            }
            return result;
        }

        /// <summary>절기 그릇: 지금 경지에서 몸에 담을 수 있는 절기 수(절정1·초절정2·화경3·현경4). 천하에선 모든 생에서 현경까지 가므로
        /// mode 는 결과를 바꾸지 않는다. balance.json realms 에 onlyIn 이 붙은 경지가 생기면 그 모드에서만 센다.</summary>
        public int Vessels(int playerLevel, string mode = "normal")
        {
            var vessels = _data.Balance.Evolution.Vessels;
            int n = 0;
            foreach (var r in _data.Balance.Realms)
            {
                if (r.Level > playerLevel) continue;
                if (r.OnlyIn != null && !r.OnlyIn.Contains(mode)) continue;
                if (vessels.TryGetValue(r.Id, out var v) && v > n) n = v;
            }
            return n;
        }

        /// <summary>문턱에 선 무공: 최고 단계 + 짝 심법이 기준 레벨 이상 + 아직 절기가 아님. 절기 데이터 순서.</summary>
        public List<EvolutionDef> AtThreshold()
        {
            int minPair = _data.Balance.Evolution.PairPassiveMinLevel;
            var list = new List<EvolutionDef>();
            foreach (var evo in _data.Evolutions)
            {
                if (_evolved.Contains(evo.Weapon)) continue;
                if (!_weapons.TryGetValue(evo.Weapon, out var lv) || lv < WeaponMax) continue;
                if (!_passives.TryGetValue(evo.Passive, out var plv) || plv < minPair) continue;
                list.Add(evo);
            }
            return list;
        }

        /// <summary>지금 깨어날 수 있는 절기들. 그릇이 남아 있을 때만 문턱 목록을 돌려준다.
        /// 돌파 순간에 여럿이면 플레이어가 하나를 고르고, 보갑은 첫 번째를 쓴다.</summary>
        public List<EvolutionDef> Awakenable(int playerLevel, string mode = "normal")
            => _evolved.Count < Vessels(playerLevel, mode) ? AtThreshold() : new List<EvolutionDef>();

        /// <summary>보갑을 열 때 깨어나는 절기(없으면 null).</summary>
        public EvolutionDef? AwakenOnChest(int playerLevel, string mode = "normal")
            => _data.Balance.Evolution.Triggers.Contains("chest") ? Awakenable(playerLevel, mode).FirstOrDefault() : null;

        /// <summary>fromLevel→toLevel 사이 돌파로 그릇이 늘었으면, 그 순간 깨어날 수 있는 절기 후보.</summary>
        public List<EvolutionDef> AwakenOnBreakthrough(int fromLevel, int toLevel, string mode = "normal")
        {
            if (!_data.Balance.Evolution.Triggers.Contains("breakthrough")) return new List<EvolutionDef>();
            if (Vessels(toLevel, mode) <= Vessels(fromLevel, mode)) return new List<EvolutionDef>();
            return Awakenable(toLevel, mode);
        }

        public void Evolve(EvolutionDef evo) => _evolved.Add(evo.Weapon);

        /// <summary>판정용 무공 레벨: 절기가 된 무공은 최고 단계로 친다(BuildLevels 와 같은 셈). 없으면 0.</summary>
        int LinkLevel(string id) =>
            !_weapons.TryGetValue(id, out var lv) ? 0 : _evolved.Contains(id) ? Math.Max(lv, WeaponMax) : lv;

        /// <summary>지금 뜰 돈오 카드(연환 데이터 순서). 두 무공이 minLevel 이상인데 아직 안 깨친 연환, 깨쳤고 둘 다 doneoGrandLevel 이상인데
        /// 아직 대성 안 한 연환. 장경각에서 복원 안 한 비급 연환은 뜨지 않는다(카드엔 '?'로 남음). restored 가 null 이면 비급도 모두 열림.
        /// 게임은 레벨업 화면이 열릴 때 이것을 레벨업 카드와 따로 보이고, 집은 것을 TakeDoneo 로 넘긴다.</summary>
        public List<DoneoCard> PendingDoneo(IReadOnlyCollection<string>? restored = null)
        {
            int grandLevel = _data.Balance.LevelUp.DoneoGrandLevel;
            var list = new List<DoneoCard>();
            foreach (var l in _data.Synergies.Links)
            {
                if (l.IsSecret && restored != null && !restored.Contains(l.ManualId)) continue;
                int a = LinkLevel(l.A), b = LinkLevel(l.B);
                if (!_links.Contains(l.Id))
                {
                    if (a >= l.MinLevel && b >= l.MinLevel) list.Add(new DoneoCard(l, false));
                }
                else if (grandLevel > 0 && !_grandLinks.Contains(l.Id) && a >= grandLevel && b >= grandLevel)
                    list.Add(new DoneoCard(l, true));
            }
            return list;
        }

        /// <summary>생 도중 저장에서 켠 연환·대성을 되돌린다(LifeSnapshot ②). 조건은 다시 보지 않는다(저장 때 이미 맞았던 것).</summary>
        internal void RestoreLinks(IEnumerable<string> links, IEnumerable<string> grand)
        {
            _links.UnionWith(links);
            _grandLinks.UnionWith(grand);
        }

        /// <summary>돈오 카드를 집는다: 연환을 켜거나 대성으로 올린다. 조건이 안 맞는 카드는 예외.</summary>
        public void TakeDoneo(DoneoCard card)
        {
            var l = card.Link;
            int a = LinkLevel(l.A), b = LinkLevel(l.B);
            if (!card.Grand)
            {
                if (a < l.MinLevel || b < l.MinLevel) throw new InvalidOperationException($"연환 조건이 안 됩니다: {l.Id}");
                _links.Add(l.Id);
            }
            else
            {
                int g = _data.Balance.LevelUp.DoneoGrandLevel;
                if (!_links.Contains(l.Id)) throw new InvalidOperationException($"아직 깨치지 않은 연환입니다: {l.Id}");
                if (g <= 0 || a < g || b < g) throw new InvalidOperationException($"대성 조건이 안 됩니다: {l.Id}");
                _grandLinks.Add(l.Id);
            }
        }

        /// <summary>뜬 돈오 카드를 모두 집는다(시뮬레이터·시험용, 플레이어는 늘 집는다고 본다). 집은 수.</summary>
        public int TakeAllDoneo(IReadOnlyCollection<string>? restored = null)
        {
            var cards = PendingDoneo(restored);
            foreach (var c in cards) TakeDoneo(c);
            return cards.Count;
        }
    }
}
