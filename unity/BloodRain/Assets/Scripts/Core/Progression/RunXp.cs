#nullable enable
// 한 판 진행기. 진기 구슬을 흡수하면 레벨이 몇 번 오르는지, 그 사이 어느 경지를 돌파했는지 알려 준다.
// 화면 쪽은 결과를 받아 레벨업 카드(LevelUps 번)와 돌파 연출(Breakthroughs 순서대로)을 큐에 쌓으면 된다.
// 심득(Growth) 배율 때문에 진기가 소수가 될 수 있어 double로 들고 있는다.
using System;
using System.Collections.Generic;
using BloodRain.Core.Data;

namespace BloodRain.Core.Progression
{
    public readonly struct AbsorbResult
    {
        public readonly int FromLevel;
        public readonly int ToLevel;
        public readonly IReadOnlyList<RealmDef> Breakthroughs;

        public AbsorbResult(int fromLevel, int toLevel, IReadOnlyList<RealmDef> breakthroughs)
        {
            FromLevel = fromLevel;
            ToLevel = toLevel;
            Breakthroughs = breakthroughs;
        }

        public int LevelUps => ToLevel - FromLevel;
    }

    public sealed class RunXp
    {
        static readonly IReadOnlyList<RealmDef> None = Array.Empty<RealmDef>();

        readonly XpCurve _curve;
        readonly Realms _realms;
        readonly string _mode;

        public int Level { get; private set; } = 1;
        /// <summary>지금 레벨에서 모은 진기(다음 레벨까지 Required 만큼 필요).</summary>
        public double Xp { get; private set; }
        /// <summary>판 전체에서 흡수한 진기(배율 적용 뒤).</summary>
        public double Total { get; private set; }
        /// <summary>심득 배율. 판 도중 심법·깨달음으로 바뀔 수 있다.</summary>
        public float Growth { get; set; }

        /// <param name="mode">Realms 에 그대로 넘긴다. 천하에선 모든 생에서 현경까지 가므로 지금은 결과를 바꾸지 않는다.</param>
        public RunXp(XpCurve curve, Realms realms, string mode = "normal", float growth = 1f)
        {
            _curve = curve;
            _realms = realms;
            _mode = mode;
            Growth = growth;
        }

        /// <summary>이 레벨 넘어 오르지 않는다(데모 생 — cheonha.json demo.maxRealm 다음 경지 문턱 - 1). null 이면 끝없이.
        /// 막힌 뒤 먹은 진기는 Total 에만 들어가고, 막대(Xp)는 가득 찬 채로 머문다.</summary>
        public int? LevelCap { get; set; }

        bool Capped => LevelCap.HasValue && Level >= LevelCap.Value;

        /// <summary>전생의 공력(넘어 본 경지 구간의 필요 진기를 줄임, GU-11f). 없으면 줄지 않는다. 아직 Life 는 넣지 않는다.</summary>
        public PastLifePower? PastLife { get; set; }

        /// <summary>지금 레벨에서 다음 레벨까지 필요한 진기. 전생의 공력이 있으면 줄인 값을 올림한다(1 이상).</summary>
        public int Required => PastLife == null
            ? _curve.Required(Level)
            : Math.Max(1, (int)Math.Ceiling(_curve.Required(Level) * PastLife.RequiredScale(Level) - 1e-6));
        /// <summary>경험치 막대 채움 비율(0~1).</summary>
        public double Progress => Xp / Required;
        public RealmDef Realm => _realms.For(Level, _mode);

        /// <summary>생 도중 저장에서 되돌린다(LifeSnapshot). 돌파 연출은 일으키지 않는다.</summary>
        internal void Restore(int level, double xp, double total)
        {
            if (level < 1) throw new ArgumentOutOfRangeException(nameof(level));
            Level = level;
            Xp = Math.Max(0, xp);
            Total = Math.Max(0, total);
        }

        /// <summary>진기를 먹지 않고 그 레벨로 바로 오른다(침방 '그 경지로 깨어나기', Life.WakeAt). 모은 진기는 0, 판 전체 진기(Total)는 그대로.
        /// 지금보다 낮거나 같으면 아무것도 바꾸지 않는다. 넘은 경지는 Absorb 와 같이 Breakthroughs 에 담는다.</summary>
        public AbsorbResult JumpTo(int level)
        {
            int from = Level;
            if (LevelCap.HasValue) level = Math.Min(level, LevelCap.Value);
            if (level <= from) return new AbsorbResult(from, from, None);
            Level = level;
            Xp = 0;
            var list = new List<RealmDef>(_realms.Breakthroughs(from, Level, _mode));
            return new AbsorbResult(from, Level, list.Count == 0 ? None : list);
        }

        /// <summary>구슬 하나(또는 한 프레임 흡수 합계)를 더한다. 배율은 여기서 곱한다.</summary>
        public AbsorbResult Absorb(double orbXp)
        {
            if (orbXp < 0) throw new ArgumentOutOfRangeException(nameof(orbXp));
            double gained = orbXp * Growth;
            Total += gained;
            Xp += gained;

            int from = Level;
            while (!Capped && Xp >= Required)
            {
                Xp -= Required;
                Level++;
            }
            if (Capped) Xp = Math.Min(Xp, Required);
            if (Level == from) return new AbsorbResult(from, from, None);

            var list = new List<RealmDef>(_realms.Breakthroughs(from, Level, _mode));
            return new AbsorbResult(from, Level, list.Count == 0 ? None : list);
        }
    }
}
