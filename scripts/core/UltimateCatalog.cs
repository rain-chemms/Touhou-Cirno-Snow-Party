using System.Collections.Generic;

namespace CirnoSnowParty.Core
{
    /// <summary>必杀技槽位：小必杀技（Q）和大必杀技（E）。</summary>
    public enum UltimateSlot
    {
        Small = 0,
        Big = 1,
    }

    /// <summary>一个可配置必杀技的静态定义。数值和规则详见 策划案/必杀技设计/琪露诺。</summary>
    public sealed class UltimateDefinition
    {
        public string Id { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public UltimateSlot Slot { get; }
        public bool CanCastInAir { get; }
        public bool SlowsFallInAir { get; }
        public float ManaCost { get; }
        /// <summary>按住持续型技能每秒消耗的灵力值；0 表示非持续消耗技能。</summary>
        public float ManaDrainPerSecond { get; }
        public string IconPath { get; }

        public UltimateDefinition(
            string id,
            string displayName,
            string description,
            UltimateSlot slot,
            bool canCastInAir,
            bool slowsFallInAir,
            float manaCost,
            string iconPath,
            float manaDrainPerSecond = 0f)
        {
            Id = id;
            DisplayName = displayName;
            Description = description;
            Slot = slot;
            CanCastInAir = canCastInAir;
            SlowsFallInAir = slowsFallInAir;
            ManaCost = manaCost;
            IconPath = iconPath;
            ManaDrainPerSecond = manaDrainPerSecond;
        }
    }

    /// <summary>琪露诺当前已设计必杀技的目录；主菜单、HUD 和战斗逻辑共用同一份数据。</summary>
    public static class UltimateCatalog
    {
        public const float SmallManaCost = 20f;
        public const float BigManaCost = 45f;

        public const string DefaultSmallId = "swordSnowMachine";
        public const string DefaultBigId = "iceFragment";

        private const string SmallIcon = "res://gameAsset/textures/ui/icons/icon_skill_dash.png";
        private const string BigIcon = "res://gameAsset/textures/ui/icons/icon_skill_burst.png";

        public static readonly UltimateDefinition[] All =
        {
            new(
                "freezingMist",
                "冷冻冰雾",
                "按住 Q 持续旋转并逐渐扩大深蓝冰雾球，按住期间持续造成无击退伤害并缓慢消耗灵力；松开 Q 时浅色冰雾爆散，瞬间造成伤害并击飞敌人。持续消耗 5 灵力值/s。P1 释放更快；P2 松开时追加环形雪球/冰锥；P3 范围×1.5；P4 释放中不会被击飞打断，击飞更强。",
                UltimateSlot.Small,
                true,
                false,
                SmallManaCost,
                SmallIcon,
                5f),
            new(
                "swordSnowMachine",
                "剑状制雪机",
                "向当前移动方向旋转冲刺挥剑，收剑蓄势后向前方及两侧大范围突刺并击飞，刺出命中特效与剑尖同步。P1 冲刺距离×1.5；P2 旋速×1.5；P3 攻击范围×1.5；P4 旋转时向四周抛洒受重力影响的雪锥。",
                UltimateSlot.Small,
                false,
                false,
                SmallManaCost,
                SmallIcon),
            new(
                "iceSpikes",
                "寒冰地刺",
                "向前方地面持续生长冰刺，区域持续 2.25 秒并反复击飞；冰刺的排列、数量、朝向、大小与生长节奏会随机变化，雪刺自身带有微弱蓝白自发光，命中由独立盒型触发体判定。P1 长度×1.5；P2 伤害×1.5；P3 生长速度×1.75；P4 生效高度×2。",
                UltimateSlot.Small,
                false,
                false,
                SmallManaCost,
                SmallIcon),
            new(
                "knightKick",
                "骑士踢",
                "短暂升空后自动瞄准最近敌人俯冲飞踢，命中击飞。P1 伤害×1.5；P2 全程提速；P3 击飞更远；P4 命中后再触发一次飞踢。",
                UltimateSlot.Small,
                true,
                false,
                SmallManaCost,
                SmallIcon),
            new(
                "iceCurl",
                "冰壶",
                "在身前放置冰壶并向前推出，攻击不分敌我，速度越快伤害与击飞越强。冰壶受重力、落地摩擦很小；停止的冰壶可被跑动角色贴地携带，携带时不会伤害或击飞角色，底部旋转圈蓝色表示可拾取、红色表示不可拾取。使用其他操作或被击飞时，冰壶按角色速度朝其朝向飞出。P1 伤害×1.5；P2 同时存在上限 5；P3 体积×2；P4 击飞更强。",
                UltimateSlot.Big,
                false,
                false,
                BigManaCost,
                BigIcon),
            new(
                "iceFragment",
                "寒冰破片",
                "发射缓慢直行的冰气雪球，命中或飞远后爆炸并随机抛射数枚受重力影响的雪锥。P1 雪球/雪锥速度×2；P2 雪锥数量增加；P3 雪锥伤害和大小×1.25；P4 连续发射两枚冰气雪球。",
                UltimateSlot.Big,
                true,
                true,
                BigManaCost,
                BigIcon),
            new(
                "freezingBeam",
                "冷冻光束",
                "朝鼠标瞄准方向发射3道扇形展开的冷冻光束；瞄准敌人时锁定其受击盒，发射方向会持续追踪该目标，持续命中范围内敌人并穿透；命中敌人或穿过地面/场景物时都会缩短射线长度，长度耗尽或飞行到最大距离后消散。可在空中释放并减缓下落，可被击飞打断。P1 射线变粗1.5倍；P2 每条射线伤害提升；P3 每条射线长度×1.5；P4 射线飞行时留下停留后随机飞散的雪球。",
                UltimateSlot.Big,
                true,
                true,
                BigManaCost,
                BigIcon),
            new(
                "snowColumnMachine",
                "雪柱机枪",
                "按住 E 蓄力，向瞄准方向连续发射带散射的小雪锥；蓄力越久数量越多，只有松开 E 时发射，蓄满后仍可继续按住保持蓄力姿势。P1 雪锥更大且伤害×1.25；P2 蓄力更快；P3 雪锥速度×1.5；P4 散射更小并具有穿透效果。",
                UltimateSlot.Big,
                true,
                true,
                BigManaCost,
                BigIcon),
        };

        private static readonly UltimateDefinition[] SmallOptions = BuildOptions(UltimateSlot.Small);
        private static readonly UltimateDefinition[] BigOptions = BuildOptions(UltimateSlot.Big);

        private static UltimateDefinition[] BuildOptions(UltimateSlot slot)
        {
            var result = new List<UltimateDefinition>();
            foreach (var definition in All)
            {
                if (definition.Slot == slot)
                {
                    result.Add(definition);
                }
            }

            return result.ToArray();
        }

        public static UltimateDefinition[] ForSlot(UltimateSlot slot)
        {
            return slot == UltimateSlot.Small ? SmallOptions : BigOptions;
        }

        public static UltimateDefinition? Get(string? id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            foreach (var definition in All)
            {
                if (definition.Id == id)
                {
                    return definition;
                }
            }

            return null;
        }

        public static string Normalize(string? id, UltimateSlot slot)
        {
            var definition = Get(id);
            if (definition != null && definition.Slot == slot)
            {
                return definition.Id;
            }

            return slot == UltimateSlot.Small ? DefaultSmallId : DefaultBigId;
        }

        public static string DisplayName(string? id)
        {
            return Get(id)?.DisplayName ?? "未装备";
        }

        public static string SlotDisplayName(UltimateSlot slot)
        {
            return slot == UltimateSlot.Small ? "小必杀技" : "大必杀技";
        }

        public static string SlotKey(UltimateSlot slot)
        {
            return slot == UltimateSlot.Small ? "Q" : "E";
        }
    }
}
