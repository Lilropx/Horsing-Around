using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

/// <summary>
/// Tô màu tường / sàn / trần / gờ chỉ cho từng phòng của căn nhà vừa sinh (bằng MaterialPropertyBlock,
/// không tạo material mới). RoomModuleBuilder dựng phòng bằng các material phẳng tên cố định:
///   Room_Wall        tường chính
///   Room_WallLower   ốp chân tường (wainscot)      -> màu tường tối đi hoặc màu gờ chỉ
///   Room_WallTile    gạch ốp (bếp / phòng tắm)     -> bảng màu gạch ốp
///   Room_Trim        len chân tường, gờ, nẹp cửa   -> bảng màu gờ chỉ
///   Room_Floor       sàn trơn (bê tông, kho)
///   Room_FloorWood   sàn gỗ ván                     -> bảng màu gỗ
///   Room_FloorTile   sàn gạch caro                  -> bảng màu gạch sàn
///   Room_Ceiling     trần
///  - SingleColor: cả nhà một màu tường, một màu sàn.
///  - PerRoomPalette: mỗi phòng bốc màu theo chủ đề phòng (RoomModule.Theme), theo seed.
/// </summary>
public class RoomPainter : MonoBehaviour
{
    public const string WallMaterialName = "Room_Wall";
    public const string WallLowerMaterialName = "Room_WallLower";
    public const string WallTileMaterialName = "Room_WallTile";
    public const string TrimMaterialName = "Room_Trim";
    public const string FloorMaterialName = "Room_Floor";
    public const string FloorWoodMaterialName = "Room_FloorWood";
    public const string FloorTileMaterialName = "Room_FloorTile";
    public const string CeilingMaterialName = "Room_Ceiling";

    public enum Mode { SingleColor, PerRoomPalette }

    [Serializable]
    public class ThemeWalls
    {
        public RoomModule.RoomTheme theme;
        public Color[] walls;
    }

    [SerializeField] private LevelGenerator levelGenerator;
    [SerializeField] private Mode mode = Mode.PerRoomPalette;
    [Tooltip("Tô cả khi bấm Sinh trong Editor (xem trước màu)")]
    [SerializeField] private bool paintInEditMode = true;

    [Header("SingleColor")]
    [SerializeField] private Color singleWall = new Color(0.72f, 0.68f, 0.6f);
    [SerializeField] private Color singleFloor = new Color(0.42f, 0.3f, 0.2f);

    [Header("PerRoomPalette")]
    [Tooltip("Màu tường dùng khi chủ đề phòng không có bảng màu riêng")]
    [SerializeField] private Color[] wallPalette =
    {
        new Color(0.55f, 0.62f, 0.5f),  // xanh rêu nhạt
        new Color(0.78f, 0.68f, 0.45f), // vàng mù tạt cũ
        new Color(0.72f, 0.55f, 0.55f), // hồng bụi
        new Color(0.52f, 0.6f, 0.68f),  // xanh xám
        new Color(0.8f, 0.76f, 0.66f),  // be
        new Color(0.6f, 0.52f, 0.62f),  // tím nhạt
        new Color(0.66f, 0.66f, 0.64f), // xám
    };
    [Tooltip("Màu tường riêng cho từng chủ đề phòng")]
    [SerializeField] private ThemeWalls[] themeWalls =
    {
        new ThemeWalls { theme = RoomModule.RoomTheme.LivingRoom, walls = new[] { new Color(0.55f, 0.62f, 0.5f), new Color(0.78f, 0.68f, 0.45f), new Color(0.7f, 0.5f, 0.42f), new Color(0.8f, 0.76f, 0.66f) } },
        new ThemeWalls { theme = RoomModule.RoomTheme.Bedroom, walls = new[] { new Color(0.72f, 0.58f, 0.6f), new Color(0.56f, 0.62f, 0.72f), new Color(0.64f, 0.58f, 0.7f), new Color(0.82f, 0.78f, 0.7f) } },
        new ThemeWalls { theme = RoomModule.RoomTheme.Bathroom, walls = new[] { new Color(0.78f, 0.84f, 0.82f), new Color(0.86f, 0.84f, 0.78f), new Color(0.7f, 0.78f, 0.84f) } },
        new ThemeWalls { theme = RoomModule.RoomTheme.Kitchen, walls = new[] { new Color(0.86f, 0.8f, 0.6f), new Color(0.74f, 0.82f, 0.7f), new Color(0.88f, 0.84f, 0.76f) } },
        new ThemeWalls { theme = RoomModule.RoomTheme.Study, walls = new[] { new Color(0.42f, 0.5f, 0.42f), new Color(0.5f, 0.36f, 0.32f), new Color(0.4f, 0.44f, 0.54f) } },
        new ThemeWalls { theme = RoomModule.RoomTheme.Storage, walls = new[] { new Color(0.6f, 0.6f, 0.58f), new Color(0.55f, 0.52f, 0.46f) } },
        new ThemeWalls { theme = RoomModule.RoomTheme.Utility, walls = new[] { new Color(0.5f, 0.54f, 0.56f), new Color(0.58f, 0.56f, 0.5f) } },
        new ThemeWalls { theme = RoomModule.RoomTheme.Dining, walls = new[] { new Color(0.62f, 0.42f, 0.38f), new Color(0.78f, 0.68f, 0.45f), new Color(0.5f, 0.58f, 0.5f) } },
    };

    [SerializeField] private Color[] floorPalette = // sàn trơn (Room_Floor)
    {
        new Color(0.45f, 0.32f, 0.2f),
        new Color(0.55f, 0.55f, 0.52f),
        new Color(0.5f, 0.38f, 0.32f),
    };
    [SerializeField] private Color[] woodFloorPalette =
    {
        new Color(0.62f, 0.44f, 0.28f), // gỗ sồi
        new Color(0.48f, 0.32f, 0.2f),  // gỗ nâu
        new Color(0.36f, 0.24f, 0.16f), // gỗ tối
        new Color(0.7f, 0.56f, 0.4f),   // gỗ sáng
    };
    [SerializeField] private Color[] tileFloorPalette =
    {
        new Color(0.86f, 0.84f, 0.8f),
        new Color(0.62f, 0.7f, 0.72f),
        new Color(0.78f, 0.66f, 0.56f),
    };
    [SerializeField] private Color[] wallTilePalette =
    {
        new Color(0.92f, 0.92f, 0.9f), // trắng
        new Color(0.68f, 0.82f, 0.8f), // xanh bạc hà
        new Color(0.66f, 0.74f, 0.86f),// xanh nhạt
        new Color(0.86f, 0.8f, 0.66f), // kem
    };
    [SerializeField] private Color[] trimPalette =
    {
        new Color(0.9f, 0.88f, 0.82f),  // trắng ngà
        new Color(0.34f, 0.22f, 0.14f), // gỗ óc chó
        new Color(0.55f, 0.38f, 0.22f), // gỗ sồi
    };
    [SerializeField] private Color corridorWall = new Color(0.6f, 0.57f, 0.5f);
    [SerializeField] private Color corridorFloor = new Color(0.38f, 0.28f, 0.19f);
    [SerializeField] private Color startWall = new Color(0.8f, 0.74f, 0.62f);
    [SerializeField] private Color startFloor = new Color(0.5f, 0.36f, 0.24f);
    [Tooltip("Lệch sáng/tối ngẫu nhiên mỗi phòng (0 = không)")]
    [SerializeField, Range(0f, 0.2f)] private float brightnessJitter = 0.06f;
    [Tooltip("Trần = màu tường nhân hệ số này")]
    [SerializeField, Range(0.3f, 1.2f)] private float ceilingFromWall = 0.85f;
    [Tooltip("Ốp chân tường = màu tường nhân hệ số này (khi không dùng màu gờ chỉ)")]
    [SerializeField, Range(0.3f, 1.2f)] private float lowerFromWall = 0.72f;

    private MaterialPropertyBlock mpb;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private readonly List<Renderer> renderers = new List<Renderer>();

    private struct RoomColors
    {
        public Color wall, lower, tile, trim, floor, wood, floorTile, ceiling;
    }

    private void OnEnable()
    {
        if (levelGenerator == null) levelGenerator = FindFirstObjectByType<LevelGenerator>();
        if (levelGenerator != null) levelGenerator.Populate += Paint;
    }

    private void OnDisable()
    {
        if (levelGenerator != null) levelGenerator.Populate -= Paint;
    }

    public void Paint(LevelGenerator gen)
    {
        if (!Application.isPlaying && !paintInEditMode) return;
        if (mpb == null) mpb = new MaterialPropertyBlock();

        var rng = new Random(gen.Seed ^ 0x5A1E7);

        // Hành lang + sảnh dùng chung một bộ màu cả nhà cho liền mạch
        Color hallTrim = Pick(trimPalette, rng, Color.white);
        Color hallWood = Pick(woodFloorPalette, rng, corridorFloor);

        foreach (RoomModule room in gen.Rooms)
        {
            var c = new RoomColors();
            if (mode == Mode.SingleColor)
            {
                c.wall = singleWall;
                c.floor = c.wood = c.floorTile = singleFloor;
                c.trim = trimPalette.Length > 0 ? trimPalette[0] : Color.white;
                c.tile = wallTilePalette.Length > 0 ? wallTilePalette[0] : Color.white;
                c.lower = singleWall * lowerFromWall;
            }
            else
            {
                bool hall = room.Category == RoomModule.RoomCategory.Corridor || room.Theme == RoomModule.RoomTheme.Hallway;
                bool start = room.Category == RoomModule.RoomCategory.Start;

                if (hall) c.wall = corridorWall;
                else if (start) c.wall = startWall;
                else c.wall = Pick(WallsFor(room.Theme), rng, corridorWall);

                if (brightnessJitter > 0f && !hall)
                {
                    float k = 1f + ((float)rng.NextDouble() * 2f - 1f) * brightnessJitter;
                    c.wall *= k;
                }

                c.trim = hall || start ? hallTrim : Pick(trimPalette, rng, Color.white);
                c.wood = hall || start ? hallWood : Pick(woodFloorPalette, rng, corridorFloor);
                c.floor = hall ? corridorFloor : start ? startFloor : Pick(floorPalette, rng, corridorFloor);
                c.floorTile = Pick(tileFloorPalette, rng, Color.white);
                c.tile = Pick(wallTilePalette, rng, Color.white);
                // Ốp chân tường: nửa số phòng dùng màu tường tối đi, nửa dùng màu gờ chỉ (ốp gỗ / sơn trắng)
                c.lower = rng.NextDouble() < 0.5 ? c.wall * lowerFromWall : c.trim;
            }

            c.ceiling = c.wall * ceilingFromWall;
            PaintRoom(room, c);
        }
    }

    private Color[] WallsFor(RoomModule.RoomTheme theme)
    {
        if (themeWalls != null)
        {
            foreach (ThemeWalls t in themeWalls)
            {
                if (t != null && t.theme == theme && t.walls != null && t.walls.Length > 0) return t.walls;
            }
        }
        return wallPalette;
    }

    private void PaintRoom(RoomModule room, RoomColors c)
    {
        room.GetComponentsInChildren(true, renderers);
        foreach (Renderer r in renderers)
        {
            Material m = r.sharedMaterial;
            if (m == null) continue;

            Color col;
            switch (m.name)
            {
                case WallMaterialName: col = c.wall; break;
                case WallLowerMaterialName: col = c.lower; break;
                case WallTileMaterialName: col = c.tile; break;
                case TrimMaterialName: col = c.trim; break;
                case FloorMaterialName: col = c.floor; break;
                case FloorWoodMaterialName: col = c.wood; break;
                case FloorTileMaterialName: col = c.floorTile; break;
                case CeilingMaterialName: col = c.ceiling; break;
                default: continue;
            }

            col.a = 1f;
            r.GetPropertyBlock(mpb);
            mpb.SetColor(BaseColorId, col);
            r.SetPropertyBlock(mpb);
        }
    }

    private static Color Pick(Color[] palette, Random rng, Color fallback) =>
        palette != null && palette.Length > 0 ? palette[rng.Next(palette.Length)] : fallback;
}
