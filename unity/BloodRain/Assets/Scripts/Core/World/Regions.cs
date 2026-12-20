#nullable enable
// 중원 지도의 지역(기획서 7장 '지역과 혈운 농도', 6장 지역 고유 적·정예). 숫자는 cheonha.json regions·world, 적은 enemies.json.
//
// 좌표는 World.Scale 과 같은 세계 m(삼류 축척, 왼쪽 위 0,0, 아래로 y 증가). cheonha.json pos 는 지도 그림 위 비율이고
// 세계 m = pos × (가로 4,000m, 세로 2,600m).
//
// 봉마곡처럼 봉인석이 모여야 보이는 지역(hiddenUntilSealStones)은 보이기 전엔 '서 있는 지역'에도 혈운 농도에도 끼지 않는다.
// 그래서 지역을 묻는 함수는 sealStones 를 받는다. null 을 주면 숨은 지역까지 모두 센다(도구·테스트용).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BloodRain.Core.Data;

namespace BloodRain.Core.World
{
    public sealed class Regions
    {
        /// <summary>서장 전용 장 이름. 청운진의 정예(강시 도부수)는 서장 생에서만 나온다.</summary>
        public const string PrologueChapter = "prologue";

        readonly WorldDef _world;
        readonly List<RegionDef> _regions;
        readonly IReadOnlyList<EnemyDef> _enemies;
        readonly IReadOnlyDictionary<string, List<string>> _elites;

        public Regions(GameData data) : this(data.Cheonha, data.Enemies, data.Elites) { }

        public Regions(CheonhaDef cheonha, IReadOnlyList<EnemyDef>? enemies = null, IReadOnlyDictionary<string, List<string>>? elites = null)
        {
            _world = cheonha.World;
            _regions = cheonha.Regions.ToList();
            if (_regions.Count == 0) throw new ArgumentException("지역이 하나도 없습니다", nameof(cheonha));
            _enemies = enemies ?? Array.Empty<EnemyDef>();
            _elites = elites ?? new Dictionary<string, List<string>>();
            foreach (var key in _elites.Keys)
                if (key.StartsWith(RegionElitePrefix, StringComparison.Ordinal) && !_regions.Any(r => RegionElitePrefix + r.Id == key))
                    throw new ArgumentException($"enemies.json elites 의 {key} 가 cheonha.json 에 없는 땅을 가리킴", nameof(elites));
        }

        public IReadOnlyList<RegionDef> All => _regions;
        public float WidthMeters => _world.WidthMeters;
        public float HeightMeters => _world.HeightMeters;

        public RegionDef Region(string id)
        {
            var r = _regions.FirstOrDefault(x => x.Id == id);
            return r ?? throw new ArgumentException($"모르는 지역: {id}", nameof(id));
        }

        // ---- 좌표 ----

        /// <summary>지도 비율(0~1) → 세계 m.</summary>
        public Vector2 ToWorld(float mapX, float mapY) => new Vector2(mapX * _world.WidthMeters, mapY * _world.HeightMeters);
        public Vector2 ToWorld(Vector2 map) => ToWorld(map.X, map.Y);

        /// <summary>세계 m → 지도 비율(0~1).</summary>
        public Vector2 ToMap(Vector2 world) => new Vector2(world.X / _world.WidthMeters, world.Y / _world.HeightMeters);

        /// <summary>지역 한가운데(세계 m).</summary>
        public Vector2 Center(RegionDef region) => ToWorld(region.Pos[0], region.Pos[1]);
        public Vector2 Center(string regionId) => Center(Region(regionId));

        public float Distance(string fromRegion, string toRegion) => Vector2.Distance(Center(fromRegion), Center(toRegion));

        /// <summary>지도 안인가(가장자리 포함).</summary>
        public bool InsideWorld(Vector2 world) =>
            world.X >= 0f && world.Y >= 0f && world.X <= _world.WidthMeters && world.Y <= _world.HeightMeters;

        /// <summary>지도 끝 밖으로 나간 위치를 가장자리로 되돌린다. 장막이 걷힌 현경에서도 지도 밖으로는 못 나간다.</summary>
        public Vector2 ClampToWorld(Vector2 world) => new Vector2(
            Math.Max(0f, Math.Min(_world.WidthMeters, world.X)),
            Math.Max(0f, Math.Min(_world.HeightMeters, world.Y)));

        // ---- 땅과 강(cheonha.json world.land·rivers) ----

        /// <summary>땅 윤곽(지도 비율). 비었으면 지도 전체를 땅으로 본다.</summary>
        public IReadOnlyList<float[]> Land => _world.Land;
        /// <summary>큰 강 꺾은선들(지도 비율).</summary>
        public IReadOnlyList<List<float[]>> Rivers => _world.Rivers;

        /// <summary>지도 비율 점이 땅 다각형 안인가(짝홀 규칙, 웹 inLand 와 같은 식). 땅 자료가 없으면 지도 안이면 참.</summary>
        public bool InLandMap(float mapX, float mapY)
        {
            var land = _world.Land;
            if (land.Count < 3) return mapX >= 0f && mapY >= 0f && mapX <= 1f && mapY <= 1f;
            bool c = false;
            for (int i = 0, j = land.Count - 1; i < land.Count; j = i++)
            {
                float xi = land[i][0], yi = land[i][1], xj = land[j][0], yj = land[j][1];
                if ((yi > mapY) != (yj > mapY) && mapX < (xj - xi) * (mapY - yi) / (yj - yi) + xi) c = !c;
            }
            return c;
        }

        /// <summary>세계 m 점이 땅 안인가.</summary>
        public bool InLand(Vector2 world) => InLandMap(world.X / _world.WidthMeters, world.Y / _world.HeightMeters);

        // ---- 서 있는 지역과 혈운 농도 ----

        /// <summary>그 지역이 지금 보이는가. sealStones 가 null 이면 모두 보인다고 본다.</summary>
        public static bool IsVisible(RegionDef region, int? sealStones) =>
            sealStones == null || region.HiddenUntilSealStones <= sealStones.Value;

        public IEnumerable<RegionDef> Visible(int? sealStones) => _regions.Where(r => IsVisible(r, sealStones));

        /// <summary>지금 서 있는 지역: 한가운데가 가장 가까운 지역. 거리가 같으면 데이터 순서가 앞선 쪽.</summary>
        public RegionDef Nearest(Vector2 world, int? sealStones = null)
        {
            RegionDef? best = null;
            float bestD = float.MaxValue;
            foreach (var r in _regions)
            {
                if (!IsVisible(r, sealStones)) continue;
                float d = Vector2.Distance(world, Center(r));
                if (d < bestD) { best = r; bestD = d; }
            }
            return best ?? throw new InvalidOperationException("보이는 지역이 없습니다");
        }

        /// <summary>혈운 농도: 가장 가까운 두 지역 값을 거리로 섞는다. v = (v1 × d2 + v2 × d1) / (d1 + d2).
        /// 지역 한가운데면 그 지역 값 그대로, 두 지역 한가운데 점이면 둘의 평균.
        /// 숨은 지역(봉마곡)은 봉인석이 다 모이기 전엔 섞지 않는다(7장): 게임에서는 늘 혼의 봉인석 수를 넘긴다(null 은 모두 보이는 시험용).</summary>
        public float Density(Vector2 world, int? sealStones = null)
        {
            RegionDef? a = null, b = null;
            float da = float.MaxValue, db = float.MaxValue;
            foreach (var r in _regions)
            {
                if (!IsVisible(r, sealStones)) continue;
                float d = Vector2.Distance(world, Center(r));
                if (d < da) { b = a; db = da; a = r; da = d; }
                else if (d < db) { b = r; db = d; }
            }
            if (a == null) throw new InvalidOperationException("보이는 지역이 없습니다");
            if (b == null || da + db <= 0f) return a.Density;
            return (a.Density * db + b.Density * da) / (da + db);
        }

        // ---- 지역에 딸린 것 ----

        /// <summary>그 지역의 지형 기믹 id(cheonha.json gimmicks). 기믹은 그 지역 안에서만, 지금 경지 축척으로 생긴다.</summary>
        public IReadOnlyList<string> Gimmicks(string regionId) => Region(regionId).Gimmicks;

        /// <summary>그 자리(서 있는 지역)의 지형 기믹.</summary>
        public IReadOnlyList<string> GimmicksAt(Vector2 world, int? sealStones = null) => Nearest(world, sealStones).Gimmicks;

        /// <summary>그 지역에서만 나오는 고유 적(enemies.json chapter 가 지역의 장 이름과 같거나, 장이 없는 땅이면 땅 열쇠 "region:id" 인 적 — RF-06a). 없으면 빈 목록.</summary>
        public IReadOnlyList<EnemyDef> LocalEnemies(string regionId)
        {
            var region = Region(regionId);
            var key = RegionElitePrefix + region.Id;
            var chapter = region.Chapter;
            return _enemies.Where(e => e.Chapter != null && (e.Chapter == chapter || e.Chapter == key)).ToList();
        }

        /// <summary>그 땅 문파가 무너진 뒤에만 섞이는 '강시가 된 그 문파 제자'(enemies.json fallenSect 가 지역의 sect 와 같은 적, GU-10b2). 없으면 빈 목록.</summary>
        public IReadOnlyList<EnemyDef> FallenSectEnemies(string regionId)
        {
            var sect = Region(regionId).Sect;
            if (sect == null) return Array.Empty<EnemyDef>();
            return _enemies.Where(e => e.FallenSect == sect).ToList();
        }

        /// <summary>정예 표 열쇠와 고유 적 chapter 칸 가운데 장 이름 대신 땅을 가리키는 것의 머리(예: "region:gaebang_hq"). 장이 없는 땅(개방 총타·남궁세가)이 제 정예(RF-03)·고유 적(RF-06a)을 갖는 길.</summary>
        public const string RegionElitePrefix = "region:";

        /// <summary>그 지역의 정예 표 그대로(대신 쓰는 표 없이). 땅 열쇠("region:id")가 있으면 그것, 없으면 그 지역 장(chapter) 표. 없거나 비었으면 null.
        /// 정예 표를 찾는 곳은 여기 하나다. Spawning.RegionSpawns 도 이걸 부른다.</summary>
        public IReadOnlyList<string>? OwnElites(string regionId)
        {
            var region = Region(regionId);
            if (_elites.TryGetValue(RegionElitePrefix + region.Id, out var own) && own.Count > 0) return own;
            var chapter = region.Chapter;
            return chapter != null && _elites.TryGetValue(chapter, out var t) && t.Count > 0 ? t : null;
        }
    }
}
