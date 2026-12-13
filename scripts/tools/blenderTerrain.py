"""生成幻想乡航拍地形与村落房屋（低多边形 + 逆向描边 + 顶点色微变化）。
运行：
  D:/Blender/5.3.0/blender.exe --background --python scripts/tools/blenderTerrain.py
导出：
  gameAsset/models/map/gensokyoTerrain/gensokyoTerrain.gltf
  gameAsset/models/map/gensokyoTerrain/villageHouse.gltf
"""
import bpy
import bmesh
import math
import os
from mathutils import Vector

ROOT = "D:/PROJECT/Godot/Touhou-Cirno-Snow-Party"
OUT_DIR = ROOT + "/gameAsset/models/map/gensokyoTerrain"
BLEND_DIR = "D:/PROJECT/3D-Models/Touhou-Cirno-Snowball-Fight模型素材/地图地形"


def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in list(bpy.data.meshes):
        bpy.data.meshes.remove(block)
    for block in list(bpy.data.materials):
        bpy.data.materials.remove(block)


def make_mat(name, color):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = 1.0
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.0
    mat.diffuse_color = (*color, 1.0)
    return mat


def smoothstep(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3.0 - 2.0 * t)


def gauss(x, y, cx, cy, radius):
    d2 = (x - cx) ** 2 + (y - cy) ** 2
    return math.exp(-d2 / (2.0 * radius * radius))


def height_at(x, y):
    r = math.hypot(x, y)
    theta = math.atan2(y, x)

    # 幻想乡盆地内部：平缓雪原
    h = 0.8 * math.sin(x * 0.05) * math.cos(y * 0.045)
    h += 0.5 * math.sin(x * 0.11 + 1.0)

    # 外围散落的山峰（不再用连续环山，避免盆地/火山口观感）
    peaks = [
        (-250.0, 40.0, 54.0, 46.0), (-190.0, 210.0, 44.0, 40.0),
        (40.0, 268.0, 58.0, 48.0), (230.0, 160.0, 40.0, 38.0),
        (300.0, -20.0, 50.0, 42.0), (180.0, -220.0, 42.0, 38.0),
        (-60.0, -290.0, 56.0, 46.0), (-260.0, -170.0, 38.0, 36.0),
    ]
    for (px, py, ph, pr) in peaks:
        h += ph * gauss(x, y, px, py, pr)

    # 妖怪之山（Godot z=-120 -> Blender y=120）
    h += 120.0 * gauss(x, y, 0.0, 150.0, 58.0)
    h += 46.0 * gauss(x, y, 0.0, 150.0, 120.0)

    # 守矢神社 / 风神之湖：主峰西侧山腰台地（参考图中神社位于山体左侧）
    plateau_d = math.hypot(x + 78.0, y - 108.0)
    if plateau_d < 46.0:
        flat = smoothstep(46.0, 24.0, plateau_d)
        h = h * (1.0 - flat) + 58.0 * flat

    lake_divine = gauss(x, y, -78.0, 108.0, 17.0)
    h -= 5.0 * lake_divine

    # 雾之湖（Godot (55,-30) -> Blender (55,30)）
    lake = gauss(x, y, 55.0, 30.0, 34.0)
    h -= 7.0 * lake

    # 幻想乡之外：平铺的现代世界原野（保持同一海拔，不做环形断崖）
    return h


def build_terrain():
    seg = 256
    rings = 72
    max_r = 520.0

    verts = [(0.0, 0.0, height_at(0.0, 0.0))]
    faces = []
    ring_start = []

    for ri in range(1, rings + 1):
        t = ri / rings
        r = max_r * (t ** 0.85)
        ring_start.append(len(verts))
        for si in range(seg):
            a = 2.0 * math.pi * si / seg
            wobble = 1.0 + 0.02 * math.sin(a * 9.0 + 0.4) + 0.012 * math.sin(a * 17.0)
            rr = r * wobble
            x = math.cos(a) * rr * 3.0
            y = math.sin(a) * rr * 3.0
            verts.append((x, y, height_at(x, y)))

    for si in range(seg):
        faces.append((0, ring_start[0] + si, ring_start[0] + (si + 1) % seg))

    for ri in range(rings - 1):
        a0 = ring_start[ri]
        a1 = ring_start[ri + 1]
        for si in range(seg):
            n = (si + 1) % seg
            faces.append((a0 + si, a1 + si, a1 + n))
            faces.append((a0 + si, a1 + n, a0 + n))

    mesh = bpy.data.meshes.new("GensokyoTerrain")
    mesh.from_pydata(verts, [], faces)
    mesh.validate()
    mesh.shade_smooth()

    obj = bpy.data.objects.new("GensokyoTerrain", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def add_vertex_tint(obj):
    mesh = obj.data
    if not mesh.vertex_colors:
        mesh.color_attributes.new(name="Col", type='BYTE_COLOR', domain='POINT')
    layer = mesh.color_attributes["Col"]
    for i, v in enumerate(mesh.vertices):
        z = v.co.z
        n = 0.96 + 0.04 * math.sin(v.co.x * 0.13) * math.cos(v.co.y * 0.11)
        # 高处略偏蓝白，低处略偏灰
        t = max(0.0, min(1.0, z / 70.0))
        r = 1.0 * n
        g = (0.98 + 0.02 * t) * n
        b = (1.0 - 0.03 * t) * n
        layer.data[i].color = (r, g, b, 1.0)


def build_outline(obj, name, thickness):
    outline_mesh = obj.data.copy()
    outline = bpy.data.objects.new(name, outline_mesh)
    bpy.context.collection.objects.link(outline)
    bm = bmesh.new()
    bm.from_mesh(outline_mesh)
    bm.normal_update()
    for v in bm.verts:
        v.co += v.normal * thickness
    for f in bm.faces:
        f.normal_flip()
    bm.to_mesh(outline_mesh)
    bm.free()
    outline_mesh.shade_smooth()
    return outline


def build_lake():
    bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=34.0, depth=0.9, location=(55.0, 30.0, -2.0))
    lake = bpy.context.active_object
    lake.name = "MistyLake"
    return lake


def make_house(name, mats, location=(0, 0, 0), rot=0.0):
    (wood, roof, snow, line) = mats
    parts = []

    def add_cube(size, loc, mat, rot_x=0.0):
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc)
        obj = bpy.context.active_object
        obj.scale = size
        obj.rotation_euler = (math.radians(rot_x), 0.0, 0.0)
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
        obj.data.materials.clear()
        obj.data.materials.append(mat)
        parts.append(obj)
        return obj

    # 墙体
    add_cube((5.0, 4.0, 2.8), (location[0], location[1], location[2] + 1.4), wood)
    # 平缓的双坡屋顶（不做旋转，避免面片散开）
    add_cube((5.8, 4.8, 0.36), (location[0], location[1], location[2] + 3.05), roof)
    add_cube((5.9, 4.9, 0.18), (location[0], location[1], location[2] + 3.30), snow)
    # 门
    add_cube((1.3, 0.12, 1.8), (location[0], location[1] - 2.02, location[2] + 0.9), line)

    bpy.ops.object.select_all(action='DESELECT')
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    house = bpy.context.active_object
    house.name = name
    house.rotation_euler[2] = rot
    return house


def main():
    clear_scene()
    os.makedirs(OUT_DIR, exist_ok=True)

    snow = make_mat("M_Snow", (0.50, 0.55, 0.62))
    rock = make_mat("M_Rock", (0.30, 0.34, 0.40))
    ice = make_mat("M_Ice", (0.42, 0.75, 0.94))
    line = make_mat("M_Line", (0.047, 0.089, 0.127))
    wood = make_mat("M_Wood", (0.42, 0.30, 0.20))
    roof = make_mat("M_Roof", (0.22, 0.28, 0.34))

    terrain = build_terrain()
    add_vertex_tint(terrain)
    terrain.data.materials.append(snow)
    terrain.data.materials.append(rock)

    # 统一使用雪材质，避免零散岩石面在雪面上形成碎裂色块
    for poly in terrain.data.polygons:
        poly.material_index = 0

    # 重新计算法线，修正少量翻转面
    bm_fix = bmesh.new()
    bm_fix.from_mesh(terrain.data)
    bmesh.ops.recalc_face_normals(bm_fix, faces=bm_fix.faces)
    bm_fix.to_mesh(terrain.data)
    bm_fix.free()
    terrain.data.update()

    outline = None  # 临时：测试是否为描边壳遮挡
    if outline is not None:
        outline.data.materials.append(line)
        for poly in outline.data.polygons:
            poly.material_index = len(outline.data.materials) - 1


    houses = []
    for i in range(3):
        h = make_house("VillageHouse%d" % i, (wood, roof, snow, line),
                       location=(i * 14.0, 0.0, 0.0))
        houses.append(h)

    # 统一导出：地形 + 房屋分开两个 gltf
    def export(objs, filename):
        bpy.ops.object.select_all(action='DESELECT')
        for o in objs:
            o.select_set(True)
        bpy.context.view_layer.objects.active = objs[0]
        bpy.ops.export_scene.gltf(
            filepath=os.path.join(OUT_DIR, filename),
            export_format='GLTF_SEPARATE',
            use_selection=True,
            export_apply=True,
            export_yup=True,
            export_normals=True,
            export_materials='EXPORT',
        )

    # 合并地形与描边为单个网格（保留多材质槽）
    bpy.ops.object.select_all(action='DESELECT')
    terrain.select_set(True)
    bpy.context.view_layer.objects.active = terrain
    terrain = bpy.context.active_object


    export([terrain], "gensokyoTerrainV19.gltf")
    export([houses[0]], "villageHouse.gltf")

    os.makedirs(BLEND_DIR, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(BLEND_DIR, "gensokyoTerrain.blend"))
    print("TERRAIN_EXPORT_DONE")


if __name__ == "__main__":
    main()
