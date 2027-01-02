# builds the skill models as FBX: blender --background --factory-startup --python fx_models.py
# holy_grenade.fbx is made from the game's own grenade, set S2V to Source2Viewer-CLI.exe and CS2_PATH to the game folder to rebuild it
# headcrab.fbx is made from Half-Life: Alyx, set ALYX_PATH to its folder to rebuild it
import math
import os
import random
import subprocess
import sys
import tempfile

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector, noise

GAME = os.environ.get('CS2_PATH', r'C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive')
ALYX = os.environ.get('ALYX_PATH', r'C:\Program Files (x86)\Steam\steamapps\common\Half-Life Alyx')
VIEWER = os.environ.get('S2V', r'D:\My\S2V\Source2Viewer-CLI.exe')
PALLET = [(4, 240), (470, 620), (750, 926), (1114, 1329), (1467, 1597), (248, 452), (626, 744), (932, 1108), (1337, 1462), (1624, 1710)]
OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'Content', 'models', 'custom_game', 'jrandomskills')

ONLY = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []


class Mesh:
    def __init__(self, *materials):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new('uv')
        self.materials = materials

    def face(self, points, uvs, material=0, smooth=False):
        f = self.bm.faces.new([self.bm.verts.new(p) for p in points])
        f.material_index = material
        f.smooth = smooth
        for loop, uv in zip(f.loops, uvs):
            loop[self.uv].uv = uv

    def lathe(self, profile, segments, material=0, smooth=True, place=Matrix(), turns=1, rows=1):
        for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
            v0, v1 = z0 * rows, z1 * rows
            for i in range(segments):
                a, b = i / segments * math.tau, (i + 1) / segments * math.tau
                pts = [(r0, a, z0), (r0, b, z0), (r1, b, z1), (r1, a, z1)]
                uvs = [(i / segments * turns, v0), ((i + 1) / segments * turns, v0), ((i + 1) / segments * turns, v1), (i / segments * turns, v1)]
                keep = [k for k in range(4) if not (k == 1 and r0 == 0) and not (k == 2 and r1 == 0)]
                self.face([place @ Vector((pts[k][0] * math.cos(pts[k][1]), pts[k][0] * math.sin(pts[k][1]), pts[k][2])) for k in keep], [uvs[k] for k in keep], material, smooth)

    def plank(self, size, place, strip, u=(0, 1), material=0, bevel=.35):
        sx, sy, sz = (v / 2 for v in size)
        b = min(bevel, sy * .9, sz * .9)
        top, bottom = (1 - v / 2048 for v in PALLET[strip])
        outline = [(-sy + b, -sz), (sy - b, -sz), (sy, -sz + b), (sy, sz - b), (sy - b, sz), (-sy + b, sz), (-sy, sz - b), (-sy, -sz + b)]
        edge = min(size[1] / 126, (top - bottom) * .4)
        for p, q in zip(outline, outline[1:] + outline[:1]):
            if abs(p[0] - q[0]) > sy:
                base = bottom if p[1] < 0 else top - edge
                v0, v1 = (base + edge * (k[0] + sy) / size[1] for k in (p, q))
            else:
                v0, v1 = (bottom + (top - bottom) * (k[1] + sz) / size[2] for k in (p, q))
            self.face([place @ Vector(c) for c in ((-sx, *p), (sx, *p), (sx, *q), (-sx, *q))], [(u[0], v0), (u[1], v0), (u[1], v1), (u[0], v1)], material)
        for side in (-1, 1):
            ring = outline if side > 0 else outline[::-1]
            cell = random.randrange(8) * .115
            self.face([place @ Vector((side * sx, *p)) for p in ring], [(cell + .01 + (p[1] + sz) / size[2] * .09, 1 - (1737 + (p[0] + sy) / size[1] * 22) / 2048) for p in ring], material)

    def tube(self, points, radii, sides=8, flat=1.0, material=0, smooth=True, wrap=1.0, stretch=.05, up=Vector((0, 0, 1)), close=True):
        points = [Vector(p) for p in points]
        rings, run = [], 0.0
        for i, p in enumerate(points):
            along = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
            side = along.cross(up)
            side = (side if side.length > .01 else along.cross(Vector((1, 0, 0)))).normalized()
            up = side.cross(along).normalized()
            run += (p - points[i - 1]).length if i else 0
            rings.append(([p + (side * math.cos(k / sides * math.tau) + up * math.sin(k / sides * math.tau) * flat) * radii[i] for k in range(sides)], run * stretch))
        for (r0, v0), (r1, v1) in zip(rings, rings[1:]):
            for k in range(sides):
                n = (k + 1) % sides
                self.face([r1[k], r1[n], r0[n], r0[k]], [(k / sides * wrap, v1), ((k + 1) / sides * wrap, v1), ((k + 1) / sides * wrap, v0), (k / sides * wrap, v0)], material, smooth)
        if close:
            for ring, order in ((rings[0][0], 1), (rings[-1][0], -1)):
                self.face(ring[::order], [(.5 + .1 * math.cos(k), .5 + .1 * math.sin(k)) for k in range(sides)], material)

    def grid(self, rows, material=0, smooth=True, wrap=1.0):
        for i, (r0, r1) in enumerate(zip(rows, rows[1:])):
            v0, v1 = i / (len(rows) - 1), (i + 1) / (len(rows) - 1)
            for k in range(len(r0) - 1):
                u0, u1 = k / (len(r0) - 1) * wrap, (k + 1) / (len(r0) - 1) * wrap
                keep = []
                for p, uv in ((r0[k], (u0, v0)), (r0[k + 1], (u1, v0)), (r1[k + 1], (u1, v1)), (r1[k], (u0, v1))):
                    if all((Vector(p) - Vector(q)).length > .002 for q, _ in keep):
                        keep.append((p, uv))
                if len(keep) > 2:
                    self.face([p for p, _ in keep], [uv for _, uv in keep], material, smooth)

    def save(self, name):
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=.0005)
        self.bm.transform(turn(-90, 'Z'))
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        obj = bpy.data.objects.new(name, mesh)
        shade = mesh.uv_layers.new(name='shade')
        shade.data.foreach_set('uv', [.117, .0703] * len(mesh.loops))
        mesh.uv_layers.active_index = 0
        for m in self.materials:
            mesh.materials.append(bpy.data.materials.get(m) or bpy.data.materials.new(m))
        bpy.context.scene.collection.objects.link(obj)
        for o in bpy.context.scene.objects:
            o.select_set(o == obj)
        os.makedirs(OUT, exist_ok=True)
        bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + '.fbx'), use_selection=True, global_scale=.01, apply_unit_scale=True,
                                 axis_forward='Y', axis_up='Z', object_types={'MESH'}, mesh_smooth_type='FACE', bake_anim=False, add_leaf_bones=False)
        print('built', name, len(mesh.polygons), 'faces', [round(x, 1) for x in obj.dimensions])


def move(x, y, z):
    return Matrix.Translation((x, y, z))


def turn(deg, axis):
    return Matrix.Rotation(math.radians(deg), 4, axis)


def ice():
    random.seed(11)
    m = Mesh('ice')
    spikes = [(0, 0, 4.2, 17, 4, 20)]
    for i in range(6):
        spikes.append((i * 60 + random.uniform(-14, 14), random.uniform(6, 9), random.uniform(2.2, 3.4), random.uniform(9, 14), random.uniform(18, 30), random.uniform(0, 60)))
    for i in range(8):
        spikes.append((i * 45 + random.uniform(-15, 15), random.uniform(14, 20), random.uniform(1.4, 2.2), random.uniform(6, 9), random.uniform(28, 46), random.uniform(0, 60)))
    for angle, dist, r, h, lean, twist in spikes:
        place = turn(angle, 'Z') @ move(dist, 0, -3) @ turn(lean, 'Y') @ turn(twist, 'Z')
        top = random.uniform(.68, .8)
        radii = [random.uniform(.82, 1.15) for _ in range(6)]
        tip = place @ Vector((random.uniform(-.3, .3) * r, random.uniform(-.3, .3) * r, h))
        rings = [[place @ Vector((r * radii[k] * s * math.cos(k * math.pi / 3), r * radii[k] * s * math.sin(k * math.pi / 3), h * z + (0 if z < .5 else random.uniform(-.05, .05) * h))) for k in range(6)] for s, z in ((.86, 0), (1, top))]
        for k in range(6):
            n = (k + 1) % 6
            u0, u1 = k / 6, (k + 1) / 6
            m.face([rings[0][k], rings[0][n], rings[1][n], rings[1][k]], [(u0, 0), (u1, 0), (u1, top), (u0, top)])
            m.face([rings[1][k], rings[1][n], tip], [(u0, top), (u1, top), ((u0 + u1) / 2, 1)])
    m.save('ice_crystals')


def grenade():
    source = os.path.join(tempfile.mkdtemp(), 'he')
    pak = os.path.join(GAME, 'game', 'csgo', 'pak01_dir.vpk')
    if not (os.path.isfile(VIEWER) and os.path.isfile(pak)):
        print('skipped holy_grenade, Source 2 Viewer or the game was not found')
        return
    subprocess.run([VIEWER, '-i', pak, '-f', 'weapons/models/grenade/hegrenade/weapon_hegrenade.vmdl_c', '-d', '-o', source, '--gltf_export_format', 'glb'], capture_output=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(source, 'weapons', 'models', 'grenade', 'hegrenade', 'weapon_hegrenade.glb'))
    body = next(o for o in bpy.context.scene.objects if o.type == 'MESH' and o.name.endswith('.body'))
    keep = body.vertex_groups['weapon_offset'].index
    m = Mesh('gold')
    data = body.data
    uv = data.uv_layers.active.data
    points = [body.matrix_world @ v.co * 39.3701 * 1.3 * 1.5 for v in data.vertices]
    inside = [any(g.group == keep and g.weight > .5 for g in v.groups) for v in data.vertices]
    shown = [p for p, k in zip(points, inside) if k]
    center = Vector([(min(p[i] for p in shown) + max(p[i] for p in shown)) / 2 for i in range(3)])
    for f in data.polygons:
        if all(inside[v] for v in f.vertices):
            m.face([points[v] - center for v in f.vertices], [uv[k].uv for k in f.loop_indices], smooth=True)
    for o in list(bpy.context.scene.objects):
        bpy.data.objects.remove(o)
    m.save('holy_grenade')


class Timber:
    # real beams with worn edges, the wood is painted by Cycles and baked into one texture
    def __init__(self):
        self.bm = bmesh.new()
        self.grain = self.bm.verts.layers.float_vector.new('grain')
        self.kind = self.bm.verts.layers.float_vector.new('kind')

    def beam(self, size, place, bevel=.7, wear=.28, iron=False):
        part = bmesh.new()
        grain, kind = part.verts.layers.float_vector.new('grain'), part.verts.layers.float_vector.new('kind')
        bmesh.ops.create_cube(part, size=1)
        long = max(range(3), key=lambda i: size[i])
        bmesh.ops.transform(part, matrix=Matrix.Diagonal((*size, 1)), verts=part.verts)
        bmesh.ops.bevel(part, geom=part.edges[:], offset=bevel, segments=2, profile=.6, affect='EDGES')
        if not iron:
            cuts = max(1, round(size[long] / 9))
            for k in range(1, cuts):
                normal = Vector([float(i == long) for i in range(3)])
                bmesh.ops.bisect_plane(part, geom=part.verts[:] + part.edges[:] + part.faces[:], plane_co=normal * (size[long] * (k / cuts - .5)), plane_no=normal)
        seed, tone = Vector([random.uniform(-90, 90) for _ in range(3)]), random.random()
        for v in part.verts:
            along, side, thick = v.co[long], v.co[(long + 1) % 3], v.co[(long + 2) % 3]
            v[grain] = Vector((along, side, thick)) + seed
            v[kind] = (tone, float(iron), 0)
            if not iron:
                push = noise.noise_vector(Vector((along * .09, side * .35, thick * .35)) + seed)
                push[long] *= 1.6
                v.co += push * wear
        part.transform(place)
        mesh = bpy.data.meshes.new('part')
        part.to_mesh(mesh)
        self.bm.from_mesh(mesh)
        bpy.data.meshes.remove(mesh)

    def bolt(self, place, r=.95):
        part = bmesh.new()
        grain, kind = part.verts.layers.float_vector.new('grain'), part.verts.layers.float_vector.new('kind')
        rings = [[part.verts.new((r * a * math.cos(k / 8 * math.tau), r * a * math.sin(k / 8 * math.tau), r * h)) for k in range(8)] for a, h in ((1, -.4), (1, .25), (.6, .55))]
        for low, high in zip(rings, rings[1:]):
            for k in range(8):
                part.faces.new((low[k], low[(k + 1) % 8], high[(k + 1) % 8], high[k]))
        part.faces.new(rings[-1])
        for v in part.verts:
            v[grain], v[kind] = v.co, (random.random(), 1, 0)
        part.transform(place)
        mesh = bpy.data.meshes.new('part')
        part.to_mesh(mesh)
        self.bm.from_mesh(mesh)
        bpy.data.meshes.remove(mesh)

    def save(self, name, texture, size=2048):
        self.bm.transform(turn(-90, 'Z'))
        self.bm.normal_update()
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        for o in bpy.context.scene.objects:
            o.select_set(o == obj)
        bpy.context.view_layer.objects.active = obj
        for f in mesh.polygons:
            f.use_smooth = True
        mesh.set_sharp_from_angle(angle=math.radians(50))
        mesh.uv_layers.new(name='uv')
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=.0015, area_weight=0, correct_aspect=True, scale_to_bounds=False)
        bpy.ops.object.mode_set(mode='OBJECT')
        paint_wood(obj, texture, size)
        mesh.materials.clear()
        mesh.materials.append(bpy.data.materials.new(texture))
        bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + '.fbx'), use_selection=True, global_scale=.01, apply_unit_scale=True,
                                 axis_forward='Y', axis_up='Z', object_types={'MESH'}, mesh_smooth_type='FACE', use_tspace=True, bake_anim=False, add_leaf_bones=False)
        print('built', name, sum(len(f.vertices) - 2 for f in mesh.polygons), 'triangles', [round(x, 1) for x in obj.dimensions])


def paint_wood(obj, texture, size):
    mat = bpy.data.materials.new('bake')
    mat.use_nodes = True
    obj.data.materials.append(mat)
    tree = mat.node_tree
    tree.nodes.clear()

    def node(kind, inputs=(), **props):
        n = tree.nodes.new('ShaderNode' + kind)
        for k, v in props.items():
            setattr(n, k, v)
        for k, v in dict(inputs).items():
            if isinstance(v, bpy.types.NodeSocket):
                tree.links.new(v, n.inputs[k])
            else:
                n.inputs[k].default_value = v
        return n

    def math_(op, a, b=0.0, c=0.0, clamp=False):
        return node('Math', {0: a, 1: b, 2: c}, operation=op, use_clamp=clamp).outputs[0]

    def ramp(v, lo, hi, a=0.0, b=1.0):
        return node('MapRange', {'Value': v, 'From Min': lo, 'From Max': hi, 'To Min': a, 'To Max': b}, interpolation_type='SMOOTHSTEP').outputs[0]

    def mix(f, a, b, mode='MIX'):
        n = node('Mix', data_type='RGBA', blend_type=mode)
        for i, v in ((0, f), (6, a), (7, b)):
            if isinstance(v, bpy.types.NodeSocket):
                tree.links.new(v, n.inputs[i])
            else:
                n.inputs[i].default_value = v
        return n.outputs[2]

    grain = node('Attribute', attribute_name='grain').outputs['Vector']
    split = node('SeparateXYZ', {0: node('Attribute', attribute_name='kind').outputs['Vector']})
    tone, iron = split.outputs[0], split.outputs[1]

    def fibre(scale, detail=6.0, warp=0.0):
        place = node('Mapping', {'Vector': grain, 'Scale': scale})
        return node('TexNoise', {'Vector': place.outputs[0], 'Scale': 1.0, 'Detail': detail, 'Roughness': .62, 'Distortion': warp}).outputs[0]

    rings = node('TexWave', {'Vector': node('Mapping', {'Vector': grain, 'Scale': (.045, .75, .9)}).outputs[0], 'Scale': .55, 'Distortion': 7.0, 'Detail': 3.0, 'Detail Scale': .8},
                 wave_type='RINGS', rings_direction='X').outputs[1]
    fine, coarse, blotch = fibre((.26, 7.5, 7.5), 3), fibre((.03, 1.3, 1.3), 4, .6), fibre((.05, .12, .12), 4)
    knots = node('TexVoronoi', {'Vector': node('Mapping', {'Vector': grain, 'Scale': (.045, .15, .02)}).outputs[0], 'Scale': 1.0, 'Randomness': 1.0}).outputs['Distance']
    knot = ramp(knots, .17, .07)
    crack = math_('MULTIPLY', ramp(fibre((.022, 2.3, 2.3), 2, .3), .375, .345), ramp(blotch, .36, .52))

    wood = mix(ramp(coarse, .30, .72), (.135, .078, .040, 1), (.40, .262, .150, 1))
    wood = mix(math_('MULTIPLY', rings, .45), wood, (.165, .092, .046, 1))
    wood = mix(math_('MULTIPLY', ramp(fine, .55, .40), .62), wood, (.075, .045, .026, 1))
    wood = mix(math_('MULTIPLY', ramp(blotch, .46, .70), .55), wood, (.300, .262, .215, 1))
    wood = mix(math_('MULTIPLY', knot, .85), wood, (.060, .032, .018, 1))
    wood = mix(math_('MULTIPLY', crack, .9), wood, (.022, .014, .009, 1))
    shift = node('HueSaturation', {'Hue': ramp(tone, 0, 1, .488, .510), 'Saturation': ramp(tone, 1, 0, .78, 1.08), 'Value': ramp(math_('FRACT', math_('MULTIPLY', tone, 7.31)), 0, 1, .74, 1.22), 'Color': wood}).outputs[0]
    metal = mix(ramp(fibre((.35, .35, .35), 6), .42, .62), (.060, .060, .064, 1), (.150, .078, .040, 1))

    round_ = node('Bevel', {'Radius': .012}, samples=8).outputs[0]
    flat = node('NewGeometry').outputs['Normal']
    bend = math_('SUBTRACT', 1.0, node('VectorMath', {0: round_, 1: flat}, operation='DOT_PRODUCT').outputs['Value'])
    close = node('AmbientOcclusion', {'Distance': .07}, samples=24).outputs['AO']
    far = node('AmbientOcclusion', {'Distance': .28}, samples=24).outputs['AO']
    worn = math_('MULTIPLY', math_('MULTIPLY', ramp(bend, .02, .16), ramp(close, .45, .9)), ramp(fibre((.2, .8, .8), 4), .38, .58))
    base = mix(math_('MULTIPLY', worn, .75), shift, (.56, .41, .26, 1))
    base = mix(iron, base, mix(math_('MULTIPLY', worn, .6), metal, (.30, .29, .28, 1)))
    dirt = math_('MULTIPLY', ramp(close, .12, .85, .30, 1.0), ramp(far, .10, .90, .55, 1.0))
    base = mix(1.0, base, node('CombineColor', {0: dirt, 1: dirt, 2: dirt}).outputs[0], 'MULTIPLY')

    height = math_('ADD', math_('MULTIPLY', fine, .35), math_('SUBTRACT', math_('MULTIPLY', coarse, .5), math_('MULTIPLY', crack, 1.0)))
    height = math_('SUBTRACT', height, math_('MULTIPLY', knot, .25))
    height = math_('MULTIPLY', height, math_('SUBTRACT', 1.0, math_('MULTIPLY', iron, .85)))
    bump = node('Bump', {'Strength': .85, 'Distance': .0065, 'Height': height, 'Normal': round_}).outputs[0]
    emit = node('Emission', {'Color': base})
    shade = node('BsdfDiffuse', {'Color': base, 'Normal': bump})
    out = node('OutputMaterial')

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 5
    scene.cycles.use_denoising = False
    prefs = bpy.context.preferences.addons['cycles'].preferences
    for backend in ('OPTIX', 'CUDA', 'HIP'):
        try:
            prefs.compute_device_type = backend
            prefs.get_devices()
            for d in prefs.devices:
                d.use = d.type != 'CPU'
            scene.cycles.device = 'GPU'
            break
        except TypeError:
            continue
    obj.scale = (.01, .01, .01)
    bpy.context.view_layer.update()
    folder = OUT.replace('models', 'materials')
    for suffix, surface, kind in (('', emit, 'EMIT'), ('_n', shade, 'NORMAL')):
        image = bpy.data.images.new(texture + suffix, size, size)
        if kind == 'NORMAL':
            image.colorspace_settings.name = 'Non-Color'
        target = node('TexImage', image=image)
        tree.nodes.active = target
        tree.links.new(surface.outputs[0], out.inputs[0])
        bpy.ops.object.bake(type=kind, margin=6, **({'normal_g': 'NEG_Y'} if kind == 'NORMAL' else {}))
        scene.render.image_settings.file_format = 'JPEG'
        scene.render.image_settings.quality = 93
        scene.view_settings.view_transform = 'Raw' if kind == 'NORMAL' else 'Standard'
        image.file_format = 'JPEG'
        image.filepath_raw = os.path.join(folder, texture + suffix + '.jpg')
        image.save(quality=93)
    obj.scale = (1, 1, 1)
    bpy.context.view_layer.update()


# the step is on the side of the player who built the wall (y+)
def barricade():
    random.seed(7)
    noise.seed_set(7)
    t = Timber()
    z = 3.0
    for k, h in enumerate((15.5, 13.6, 16.2, 12.8, 14.8, 14.4)):
        t.beam((124.5 + random.uniform(-3, 1.2), 2.7, h), move(random.uniform(-.9, .9), 1.35 if k % 2 else -1.35, z + h / 2) @ turn(random.uniform(-.55, .55), 'Y') @ turn(random.uniform(-1.6, 1.6), 'X'), bevel=.55)
        z += h - 2.7
    for x in (-59, 0, 59):
        t.beam((7.6, 5.4, 78), move(x, 5.2, 36) @ turn(random.uniform(-.4, .4), 'Y'), bevel=.8)
        t.beam((8.4, 3.2, 74), move(x, -4.2, 36.5) @ turn(random.uniform(-.5, .5), 'Y'), bevel=.65)
    rise, run = 60, 50.4
    for side in (-1, 1):
        t.beam((math.hypot(rise, run) - 3.5, 2.9, 8.0), move(side * 29.5, -4.0, 38.5) @ turn(side * math.degrees(math.atan2(rise, run)), 'Y'), bevel=.65)
    t.beam((129, 14.6, 5.6), move(0, .8, 75.2) @ turn(.25, 'Y'), bevel=.95)
    t.beam((127, 5.0, 8.6), move(0, 5.6, .6), bevel=.9)
    t.beam((127, 4.2, 7.4), move(0, -4.9, .4) @ turn(-.3, 'Y'), bevel=.8)
    for y in (11.4, 18.1):
        t.beam((99 + random.uniform(-1.5, 1.5), 6.4, 3.4), move(random.uniform(-.6, .6), y, 37.3) @ turn(random.uniform(-.3, .3), 'Y'), bevel=.6)
    for x in (-42, 0, 42):
        t.beam((4.8, 14.6, 4.4), move(x, 14.2, 33.6), bevel=.55)
        t.beam((4.4, 19, 4.4), move(x, 13.6, 26.2) @ turn(47, 'X'), bevel=.55)
        t.beam((5.6, 3.4, 26), move(x, 4.6, 24), bevel=.55)
    for x in (-53, 53):
        t.beam((4.4, 15.6, 6.6), move(x, .8, 75.2), bevel=.35, iron=True)
        for y in (-3.8, 5.4):
            t.bolt(move(x, y, 78.4))
        for y, tilt in ((8.7, -90), (-7.1, 90)):
            t.bolt(move(x, y, 75.2) @ turn(tilt, 'X'))
    for x in (-59, 0, 59):
        for h in (10.5, 23, 48, 62):
            t.bolt(move(x + random.uniform(-1.4, 1.4), 7.9, h) @ turn(-90, 'X'), .85)
            t.bolt(move(x + random.uniform(-1.6, 1.6), -5.8, h) @ turn(90, 'X'), .85)
    for x in (-42, 0, 42):
        for y in (11.4, 18.1):
            t.bolt(move(x, y, 38.9), .75)
    t.save('barricade', 'timber')


def baseball():
    m = Mesh('ball')
    r, rows, cols = 2.3, 20, 32
    for i in range(rows):
        for k in range(cols):
            pts, uvs = [], []
            for du, dv in ((0, 0), (1, 0), (1, 1), (0, 1)):
                lon, lat = (k + du) / cols * math.tau - math.pi, (i + dv) / rows * math.pi - math.pi / 2
                if (i + dv) % rows == 0 and du == dv:
                    continue
                pts.append((r * math.cos(lat) * math.cos(lon), r * math.cos(lat) * math.sin(lon), r * math.sin(lat)))
                uvs.append(((k + du) / cols, (i + dv) / rows))
            m.face(pts, uvs, smooth=True)
    m.save('baseball')


def hook():
    m = Mesh('steel', 'rope')
    ahead = turn(90, 'Y')
    m.lathe([(0, -25), (2.6, -25), (3.4, -24), (3.4, -13), (4.6, -12), (4.6, -5), (3.2, -3.5), (0, -1)], 14, place=ahead, smooth=False, turns=1, rows=.05)
    m.tube([(-28.5 + 4.2 * math.cos(k / 16 * math.tau), 0, 4.2 * math.sin(k / 16 * math.tau)) for k in range(17)], [1.0] * 17, up=Vector((0, 1, 0)), close=False)
    for k in range(6):
        m.tube([(-17 + k * 1.5 - 4.5, 4.1 * math.cos(j / 14 * math.tau), 4.1 * math.sin(j / 14 * math.tau)) for j in range(15)], [.85] * 15, sides=6, material=1, stretch=.12, up=Vector((1, 0, 0)), close=False)
    for k in range(4):
        place = turn(k * 90 + 45, 'X')
        path = [(-8, 0, 3.4), (-9, 0, 7.5), (-8, 0, 12), (-4.6, 0, 15.6), (.6, 0, 17.2), (5.2, 0, 16.4), (9.6, 0, 13.6)]
        m.tube([place @ Vector(p) for p in path], [2.0, 2.0, 1.9, 1.8, 1.6, 1.2, .12], sides=6, flat=.62, smooth=False, up=place.to_3x3() @ Vector((1, 0, 0)))
    m.save('grapple_hook')


def barrel():
    m = Mesh('barrel', 'steel')
    r, h = 11.6, 35
    side = [(r, 0), (r + .5, .4), (r + .5, 1.1), (r, 1.5), (r, 10.7), (r + .75, 11.4), (r + .75, 12.2), (r, 12.9), (r, 22.1), (r + .75, 22.8), (r + .75, 23.6), (r, 24.3), (r, h - 1.5), (r + .5, h - 1.1), (r + .5, h - .4), (r, h)]
    m.lathe([(a, b) for a, b in side], 32, rows=1 / h)
    m.lathe([(r, h), (r - .7, h), (r - .9, h - 1), (0, h - 1)], 32, material=1, rows=.1)
    m.lathe([(0, 0), (r, 0)], 32, material=1)
    for x, y, s in ((6.5, 3, 1.9), (-6, -4, 1.1)):
        m.lathe([(s, 0), (s, .8), (s * .75, 1.1), (0, 1.1)], 8, material=1, smooth=False, place=move(x, y, h - 1))
    m.bm.transform(Matrix.Scale(1.38, 4))
    m.save('barrel')


# the hats hang on the clip_limit attachment of the head bone: x is up, y is forward, z is left
HEAD = Matrix(((0, 0, 1, -7), (1, 0, 0, -6), (0, 1, 0, 0), (0, 0, 0, 1)))


def bunny_ears():
    m = Mesh('fur', 'fur_pink', 'band')
    arc = [(0, 4.75 * math.cos(t), 2.4 + 5.7 * math.sin(t)) for t in (math.radians(a) for a in range(-12, 193, 12))]
    m.tube([HEAD @ Vector(p) for p in arc], [.55] * len(arc), sides=8, material=2, up=HEAD.to_3x3() @ Vector((1, 0, 0)))
    for side in (-1, 1):
        lean = move(0, side * 2.5, 7.4) @ turn(-side * 13, 'X') @ turn(-6, 'Y')
        outer, inner = [], []
        for t in [k / 12 for k in range(13)]:
            wide = 2.0 * math.sin(math.pi * min(1, .20 + t * .80)) ** .6 * (1 - .18 * t) + .08
            bend = -1.7 * max(0, t - .45) ** 2 * (4 if side > 0 else 1.2)
            outer.append((HEAD @ lean @ Vector((bend, 0, t * 12.5 - .6)), wide))
            if .08 < t < .9:
                inner.append((HEAD @ lean @ Vector((bend + .52, 0, t * 12.5 - .6)), wide * .62))
        front = HEAD.to_3x3() @ Vector((1, 0, 0))
        m.tube([p for p, _ in outer], [w for _, w in outer], sides=12, flat=.34, material=0, up=front, wrap=2)
        m.tube([p for p, _ in inner], [w for _, w in inner], sides=10, flat=.30, material=1, up=front, wrap=2)
    m.save('bunny_ears')


def jester_hat():
    m = Mesh('felt_purple', 'felt_gold', 'gold')
    crown = [(5.1, 3.2), (5.25, 4.4), (4.9, 6.4), (3.9, 8.2), (2.2, 9.4), (0, 9.8)]
    place = HEAD @ move(-.2, 0, 0) @ Matrix.Diagonal((1.05, .95, 1, 1))
    m.lathe(crown, 24, place=place)
    m.lathe([(5.2, 2.6), (5.75, 2.9), (5.75, 4.3), (5.2, 4.6)], 24, material=1, place=place)
    for k, (angle, length) in enumerate(((90, 1.0), (-90, 1.0), (180, .9), (35, .72), (-35, .72))):
        way = turn(angle, 'Z')
        path = [Vector((1.4 + 9.0 * length * math.sin(t * 1.9), 0, 8.0 + 6.4 * length * math.sin(t * 2.75) - 3.4 * t * t)) for t in [j / 10 for j in range(11)]]
        m.tube([place @ way @ p for p in path], [3.0 * (1 - j / 10) ** .8 + .35 for j in range(11)], sides=12, material=k % 2, up=place.to_3x3() @ way.to_3x3() @ Vector((0, 1, 0)))
        ball = [(.95 * math.sin(i / 8 * math.pi), -.95 * math.cos(i / 8 * math.pi)) for i in range(9)]
        ball[0], ball[-1] = (0, -.95), (0, .95)
        m.lathe(ball, 12, material=2, place=place @ way @ move(*(path[-1] + Vector((.3, 0, -.5)))))
    m.save('jester_hat')


# the shell follows the head hitbox of the agents, a capsule on the head bone, so shots that hit the helmet hit the head
# the mask version is for the SAS agent, whose gas mask already sticks out of the hitbox
HITBOX = (Vector((1.8, 0, -1.0)), Vector((.2, 0, 3.5)), 4.3)


def astronaut_helmet(name='astronaut_helmet', shell=.5, bulge=.45):
    m = Mesh('suit_white', 'visor', 'suit_grey', 'stripe')
    low, high, radius = HITBOX
    middle, axis, floor = (low + high) / 2, high - low, -4.3

    def outside(p):
        return (p - low - axis * min(1, max(0, (p - low).dot(axis) / axis.length_squared))).length - radius

    def at(theta, phi, grow=shell):
        way = Vector((math.cos(theta), math.sin(theta) * math.cos(phi), math.sin(theta) * math.sin(phi)))
        near, far = 0.0, 12.0
        for _ in range(24):
            half = (near + far) / 2
            near, far = (near, half) if outside(middle + way * half) > grow else (half, far)
        p = middle + way * near
        return HEAD @ Vector((p.x, p.y, max(p.z, floor)))

    def opening(phi, grow=0.0):
        wide, tall = math.radians(70 + grow), math.radians((40 if math.sin(phi) > 0 else 46) + grow)
        return ((abs(math.cos(phi)) / wide) ** 2.7 + (abs(math.sin(phi)) / tall) ** 2.7) ** (-1 / 2.7)

    around = [k / 48 * math.tau for k in range(49)]
    m.grid([[at(opening(p) + (math.pi - opening(p)) * t / 18, p) for p in around] for t in range(18, -1, -1)], 0)
    m.grid([[at(opening(p, 2) * t / 12, p, shell - .18 + (bulge - shell + .18) * (1 - (t / 12) ** 4)) for p in around] for t in range(12, -1, -1)], 1)
    for grow, thick, out, material in ((2.2, .30, shell - .15, 0), (-1.6, .17, shell - .1, 2)):
        ring = [at(opening(p, grow), p, out) for p in around]
        m.tube(ring + ring[1:3], [thick] * (len(ring) + 2), sides=8, material=material, close=False)
    m.grid([[at(math.radians(a), math.pi / 2 + side * .085 / math.sin(math.radians(a)), shell + .06) for side in (-1, -.5, 0, .5, 1)] for a in range(166, 44, -3)], 3)
    m.lathe([(3.1, -5.1), (3.9, -5.1), (4.05, -4.9), (4.05, -4.4), (3.9, -4.1), (3.3, -3.6)], 32, material=2, place=HEAD @ move(1.5, 0, 0))
    for side in (-1, 1):
        cap = HEAD @ move(-.2, side * (3.9 + shell), .9) @ turn(-side * 90, 'X')
        m.lathe([(1.7, -.8), (1.7, .5), (1.5, .68), (1.0, .68)], 24, place=cap)
        m.lathe([(1.0, .68), (.9, .5), (.4, .5), (.3, .62), (0, .62)], 24, material=2, place=cap)
    bmesh.ops.remove_doubles(m.bm, verts=m.bm.verts, dist=.0005)
    bmesh.ops.recalc_face_normals(m.bm, faces=m.bm.faces)
    m.save(name)


def astronaut_helmet_mask():
    astronaut_helmet('astronaut_helmet_mask', .9, 2.0)


# the strap sits around the forehead at the average size of the agents, the pad behind the lamp closes the gap on small heads
def headlamp():
    m = Mesh('strap', 'lamp_orange', 'suit_grey', 'steel', 'lamp_lens')

    def loft(place, rings, material):
        around = [k / 32 * math.tau for k in range(33)]
        curve = lambda v: math.copysign(abs(v) ** .5, v)
        m.grid([[place @ Vector((out, wide * curve(math.cos(a)), tall * curve(math.sin(a)))) for a in around] for out, wide, tall in rings], material)

    def band(angle, high, grow=0.0):
        front, side = math.cos(angle), math.sin(angle)
        size = grow - .22 * high
        return HEAD @ Vector((.8 + (3.9 if front > 0 else 5.0) * front + size * front, (3.9 + size) * side, 4.45 + .6 * front + high))

    around = [k / 40 * math.tau for k in range(41)]
    for low, high, material in ((-.62, -.2, 0), (-.2, .2, 1), (.2, .62, 0)):
        m.grid([[band(a, h, .14) for a in around] for h in (low, high)], material)
    m.grid([[band(a, h, g) for a in around] for h, g in ((.62, .14), (.62, -.14), (-.62, -.14), (-.62, .14))], 0)

    crown = [math.radians(a) for a in range(8, 173, 8)]

    def over(angle, side, grow):
        return HEAD @ Vector((.8 + ((3.9 if math.cos(angle) > 0 else 5.0) + grow) * math.cos(angle), side, 4.5 + (2.85 + grow) * math.sin(angle) ** .8))

    m.grid([[over(a, side, grow) for a in crown] for side, grow in ((-.55, -.1), (-.55, .1), (.55, .1), (.55, -.1), (-.55, -.1))], 0)

    lamp = HEAD @ move(4.65, 0, 5.1) @ turn(8, 'Y')
    loft(lamp, [(-1.5, 0, 0), (-1.5, 1.2, .85), (0, 1.5, 1.05), (.1, 1.5, 1.05)], 0)
    loft(lamp, [(.1, 1.7, 1.05), (.25, 1.95, 1.22), (1.15, 1.95, 1.22), (1.4, 1.75, 1.05), (1.4, 0, 0)], 2)
    loft(lamp @ move(.7, 0, 1.2), [(-.32, .7, .12), (.32, .7, .12)], 1)
    ahead = lamp @ move(1.4, 0, 0) @ turn(90, 'Y')
    m.lathe([(1.02, -.1), (1.02, .3), (.95, .38), (.84, .38), (.78, .16)], 28, material=3, place=ahead)
    m.lathe([(.78, .16), (.6, .26), (.32, .33), (0, .36)], 28, material=4, place=ahead)
    for side in (-1, 1):
        small = ahead @ move(0, side * 1.36, 0)
        m.lathe([(.3, -.1), (.3, .1), (.22, .14)], 14, material=3, place=small)
        m.lathe([(.22, .14), (.12, .19), (0, .21)], 14, material=4, place=small)

    pack = HEAD @ move(-4.15, 0, 3.85) @ turn(180, 'Z')
    loft(pack, [(-.1, 1.5, .85), (.1, 1.7, 1.0), (.95, 1.7, 1.0), (1.2, 1.5, .85), (1.2, 0, 0)], 2)
    loft(pack @ move(1.2, 0, .1), [(0, 1.0, .16), (.06, 1.0, .16), (.06, 0, 0)], 1)
    wire = [band(math.radians(a), .75, .12) for a in range(20, 165, 8)]
    m.tube(wire, [.1] * len(wire), sides=6)

    bmesh.ops.remove_doubles(m.bm, verts=m.bm.verts, dist=.0005)
    bmesh.ops.recalc_face_normals(m.bm, faces=m.bm.faces)
    m.save('headlamp')


def wall():
    m = Mesh('breach_wall')
    r, h, n = 100, 24, 64
    for i in range(n):
        a, b = i / n * math.tau, (i + 1) / n * math.tau
        pts = [(r * math.cos(a), r * math.sin(a), 0), (r * math.cos(b), r * math.sin(b), 0), (r * math.cos(b), r * math.sin(b), h), (r * math.cos(a), r * math.sin(a), h)]
        uvs = [(i / n * 24, 0), ((i + 1) / n * 24, 0), ((i + 1) / n * 24, 1), (i / n * 24, 1)]
        m.face(pts, uvs)
    m.save('breach_wall')


# the shell hangs on the c4 attachment of the upper spine bone: x is up, y is forward, z is left
def headcrab():
    source = tempfile.mkdtemp()
    pak = os.path.join(ALYX, 'game', 'hlvr', 'pak01_dir.vpk')
    if not (os.path.isfile(VIEWER) and os.path.isfile(pak)):
        print('skipped headcrab, Source 2 Viewer or Half-Life: Alyx was not found')
        return
    subprocess.run([VIEWER, '-i', pak, '--game', os.path.join(ALYX, 'game', 'hlvr', 'gameinfo.gi'), '-f', 'models/creatures/zombie_classic/zombie_classic.vmdl_c', '-o', source,
                    '--gltf_export_format', 'glb', '--gltf_export_materials'], capture_output=True, cwd=source)
    folder = os.path.join(source, 'models', 'creatures', 'zombie_classic')
    bpy.ops.import_scene.gltf(filepath=os.path.join(folder, 'zombie_classic.glb'))
    body = next(o for o in bpy.context.scene.objects if o.type == 'MESH' and o.name.endswith('zombie_classic_headcrab'))
    fewer = body.modifiers.new('fewer', 'DECIMATE')
    fewer.ratio = .5
    shown = body.evaluated_get(bpy.context.evaluated_depsgraph_get())
    data = shown.to_mesh()
    uv = data.uv_layers.active.data
    points = []
    for v in data.vertices:
        p = body.matrix_world @ v.co
        points.append(HEAD @ (Vector((.035 - p.y, p.x, p.z - 1.625)) * 39.3701 * 1.04 + Vector((-.9, 0, 1.6))))
    m = Mesh('headcrab')
    for f in data.polygons:
        m.face([points[v] for v in f.vertices], [uv[k].uv for k in f.loop_indices], smooth=True)
    for o in list(bpy.context.scene.objects):
        bpy.data.objects.remove(o)
    m.save('headcrab')
    for suffix, part in (('', 'color'), ('_n', 'normal')):
        file = next(f for f in os.listdir(folder) if f.startswith(f'headcrab_classic_{part}'))
        image = bpy.data.images.load(os.path.join(folder, file))
        image.colorspace_settings.name = 'Non-Color'
        image.scale(1024, 1024)
        image.file_format = 'JPEG'
        image.filepath_raw = os.path.join(OUT.replace('models', 'materials'), 'headcrab' + suffix + '.jpg')
        image.save(quality=92)


SPINE = (Matrix.Translation((-2.197727, -7.073534, 1.128739)) @ Quaternion((.714191, .698821, -.022778, -.032574)).to_matrix().to_4x4()).inverted()
SCUTES = [(0, .70), (0, .35), (0, 0), (0, -.35), (0, -.70)] + [(side * x, y) for side in (-1, 1) for x, y in ((.45, .55), (.56, .18), (.55, -.20), (.42, -.57))]


def money():
    m = Mesh('money')
    lx, ly, lz, cols = 5.5, 2.5, 3.6, 8
    sag = lambda x: .22 * (x / lx) ** 2
    xs = [-lx + 2 * lx * k / cols for k in range(cols + 1)]
    u = lambda x: .5 + x / lx * .49
    for a, b in zip(xs, xs[1:]):
        top = lambda x, y: Vector((x, y, lz - sag(x)))
        m.face([top(a, -ly), top(b, -ly), top(b, ly), top(a, ly)], [(u(a), .54), (u(b), .54), (u(b), .99), (u(a), .99)])
        m.face([(a, ly, 0), (b, ly, 0), (b, -ly, 0), (a, -ly, 0)], [(u(a), .54), (u(b), .54), (u(b), .99), (u(a), .99)])
        for y in (-ly, ly):
            m.face([(a, y, 0), (b, y, 0), top(b, y), top(a, y)], [(u(a), .23), (u(b), .23), (u(b), .5), (u(a), .5)])
    for x in (-lx, lx):
        m.face([(x, -ly, 0), (x, ly, 0), (x, ly, lz - sag(x)), (x, -ly, lz - sag(x))], [(.1, .23), (.55, .23), (.55, .5), (.1, .5)])
    w, g = 1.0, .09
    ring = [(-ly - g, -g), (ly + g, -g), (ly + g, lz + g), (-ly - g, lz + g)]
    for (y0, z0), (y1, z1) in zip(ring, ring[1:] + ring[:1]):
        m.face([(-w, y0, z0), (w, y0, z0), (w, y1, z1), (-w, y1, z1)], [(.1, .03), (.3, .03), (.3, .17), (.1, .17)])
    for x in (-w, w):
        for (y0, z0), (y1, z1) in zip(ring, ring[1:] + ring[:1]):
            inner = lambda y, z: (x, max(-ly, min(ly, y)), max(0, min(lz - sag(w), z)))
            m.face([(x, y0, z0), (x, y1, z1), inner(y1, z1), inner(y0, z0)], [(.1, .03), (.3, .03), (.3, .05), (.1, .05)])
    bmesh.ops.remove_doubles(m.bm, verts=m.bm.verts, dist=.0005)
    m.bm.transform(Matrix.Scale(1.4, 4))
    bmesh.ops.recalc_face_normals(m.bm, faces=m.bm.faces)
    m.save('money')


# a wall camera, x is forward, the wall is 8 units behind the origin
def camera():
    m = Mesh('suit_white', 'suit_grey', 'steel', 'lamp_lens', 'stripe')

    def loft(place, rings, material, power=.35):
        around = [k / 28 * math.tau for k in range(29)]
        curve = lambda v: math.copysign(abs(v) ** power, v)
        m.grid([[place @ Vector((out, wide * curve(math.cos(a)), tall * curve(math.sin(a)))) for a in around] for out, wide, tall in rings], material)

    loft(Matrix(), [(-3.6, 0, 0), (-3.6, 1.5, 1.4), (-3.2, 1.8, 1.7), (4.2, 1.8, 1.7), (4.2, 1.6, 1.5)], 0)
    loft(Matrix(), [(4.2, 1.6, 1.5), (3.9, 1.5, 1.4), (3.9, 0, 0)], 1)
    loft(move(.9, 0, 1.75), [(-4.4, 0, 0), (-4.4, 2.0, .16), (5.0, 2.1, .16), (5.0, 0, 0)], 0)
    loft(move(0, 0, 0), [(-2.7, 1.86, 1.76), (-2.2, 1.86, 1.76)], 1)
    ahead = move(3.9, 0, -.1) @ turn(90, 'Y')
    m.lathe([(1.15, 0), (1.15, .55), (1.0, .62), (.85, .2)], 28, material=2, place=ahead)
    m.lathe([(.85, .2), (.6, .38), (.3, .48), (0, .5)], 28, material=3, place=ahead)
    m.lathe([(.2, 0), (.2, .12), (0, .16)], 12, material=4, place=move(3.9, 1.2, 1.0) @ turn(90, 'Y'))
    m.tube([(-1.6, 0, -1.6), (-1.6, 0, -2.6), (-2.6, 0, -3.2), (-7.4, 0, -3.2)], [.55, .55, .55, .55], sides=12, material=1)
    m.lathe([(0, 0), (2.0, 0), (2.0, .5), (1.6, .7), (0, .7)], 24, material=1, place=move(-8, 0, -3.2) @ turn(90, 'Y'))
    for a in range(45, 360, 90):
        m.lathe([(.26, 0), (.26, .2), (0, .26)], 6, material=2, smooth=False, place=move(-7.3, 1.5 * math.cos(math.radians(a)), -3.2 + 1.5 * math.sin(math.radians(a))) @ turn(90, 'Y'))
    m.tube([(-3.5, .6, -.3), (-5.2, .8, -.6), (-6.2, .6, -2.0), (-7.4, .4, -2.6)], [.16] * 4, sides=6, material=1)
    bmesh.ops.remove_doubles(m.bm, verts=m.bm.verts, dist=.0005)
    bmesh.ops.recalc_face_normals(m.bm, faces=m.bm.faces)
    m.save('camera')


def carapace(x, y):
    r, a = np.hypot(x, y), np.arctan2(y, x)
    first, second = np.full(r.shape, 9.0), np.full(r.shape, 9.0)
    for px, py in SCUTES:
        d = np.hypot((x - px) * 1.12, y - py)
        second = np.where(d < first, first, np.minimum(second, d))
        first = np.minimum(first, d)
    side = np.abs(np.mod(a / math.tau * 24, 1) - .5) * 2
    rim = r > .84
    groove = np.where(rim, np.minimum((1 - side) * .13, np.abs(r - .84)), np.minimum((second - first) * .55, np.abs(r - .84)))
    core = np.where(rim, np.clip(1 - np.maximum(side, np.abs(r - .92) / .08), 0, 1), np.clip(1 - first / .26, 0, 1))
    return r, groove, core


def turtle():
    size = 1024
    u, v = np.meshgrid((np.arange(size) + .5) / size * 2 - 1, (np.arange(size) + .5) / size * 2 - 1)
    u, v = u * 1.04, v * 1.04
    rng = np.random.default_rng(4)

    def cloud(cells):
        out, amp = np.zeros((size, size)), 1.0
        for _ in range(5):
            grid = rng.random((cells + 2, cells + 2))
            t = np.linspace(0, cells, size, endpoint=False)
            i, f = t.astype(int), t % 1
            f = f * f * (3 - 2 * f)
            top = grid[i][:, i] * (1 - f) + grid[i][:, i + 1] * f
            low = grid[i + 1][:, i] * (1 - f) + grid[i + 1][:, i + 1] * f
            out += amp * (top * (1 - f[:, None]) + low * f[:, None])
            cells, amp = cells * 2, amp * .5
        return out / 1.9375

    r, groove, core = carapace(u + (cloud(7) - .5) * .05, v + (cloud(7) - .5) * .05)
    crease = np.clip(1 - groove / .022, 0, 1)
    rings = .5 + .5 * np.sin(core * 46 + cloud(9) * 5)
    pale = np.clip(core * 1.5 - .25 + (cloud(12) - .5) * .9, 0, 1)[..., None]
    paint = np.array([.085, .115, .030]) * (1 - pale) + np.array([.480, .350, .090]) * pale
    paint = paint * (.80 + .20 * rings * (1 - core * .5) + .5 * (cloud(40) - .5))[..., None]
    paint = paint * (1 - .86 * crease)[..., None]
    paint = np.where((r > 1.015)[..., None], np.array([.50, .42, .25]) * (.8 + .4 * cloud(20))[..., None], np.clip(paint, 0, 1))
    high = np.clip(groove / .035, 0, 1) ** .6 + .05 * rings * (r < .84) + .10 * cloud(40)
    dx, dy = (np.roll(high, -1, 1) - np.roll(high, 1, 1)) * 5, (np.roll(high, -1, 0) - np.roll(high, 1, 0)) * 5
    long = np.sqrt(dx * dx + dy * dy + 1)
    slope = np.dstack([.5 - dx / long / 2, .5 - dy / long / 2, .5 + .5 / long])
    for suffix, data in (('', np.where(paint <= .0031308, paint * 12.92, 1.055 * np.clip(paint, 0, 1) ** (1 / 2.4) - .055)), ('_n', slope)):
        image = bpy.data.images.new('shell' + suffix, size, size)
        image.colorspace_settings.name = 'Non-Color'
        image.pixels.foreach_set(np.dstack([data, np.ones((size, size))]).astype(np.float32).ravel())
        image.file_format = 'JPEG'
        image.filepath_raw = os.path.join(OUT.replace('models', 'materials'), 'shell' + suffix + '.jpg')
        image.save(quality=93)

    m = Mesh('shell')
    place = SPINE @ move(-6.5, -4.2, 0) @ turn(7, 'Z')
    wide, tall, deep, rows, cols = 12.6, 15.6, 9.2, 30, 72

    def point(r, a):
        x, y = r * math.cos(a), r * math.sin(a)
        _, groove, core = (float(k) for k in carapace(np.array(x), np.array(y)))
        lift = deep * max(0, 1 - min(r, 1) ** 2.3) ** .72 + 1.3 + (.75 * min(1, groove / .05) ** .7 + .35 * core) * (1 - max(0, r - .97) / .03)
        return place @ Vector((y * tall * (1 + .05 * y), -lift + max(0, r - .80) * 3.4, x * wide)), (.5 + x / 2.08, .5 + y / 2.08)

    def under(r, a):
        x, y = r * math.cos(a), r * math.sin(a)
        return place @ Vector((y * tall * (1 + .05 * y), .9 - (r > .9) * .5, x * wide))

    for k in range(cols):
        a, b = k / cols * math.tau, (k + 1) / cols * math.tau
        for i in range(rows):
            lo, hi = (i / rows) ** .85, ((i + 1) / rows) ** .85
            quad = [point(lo, a), point(lo, b), point(hi, b), point(hi, a)][0 if i else 1:]
            m.face([p for p, _ in quad], [t for _, t in quad], smooth=True)
        m.face([point(1, a)[0], point(1, b)[0], under(1, b), under(1, a)], [(.985, .985)] * 4)
        m.face([under(1, a), under(1, b), under(0, a)], [(.985, .985)] * 3)
    bmesh.ops.remove_doubles(m.bm, verts=m.bm.verts, dist=.0005)
    bmesh.ops.recalc_face_normals(m.bm, faces=m.bm.faces)
    m.save('turtle_shell')


# hangs on the c4 attachment like the shell, build_fx.py needs the printed nozzle ends (NOZZLES)
def jetpack():
    m = Mesh('suit_white', 'stripe', 'suit_grey', 'steel')
    place = SPINE @ move(-4.5, -4.6, 0) @ turn(7, 'Z')

    def at(back, side, up=0):
        return place @ move(up, -back, side) @ turn(90, 'Y')

    def block(back, side, up, deep, wide, tall, material, soft=.35):
        spot = place @ move(up, -back, side)
        rings = [(-tall, deep - soft, wide - soft), (-tall + soft, deep, wide), (tall - soft, deep, wide), (tall, deep - soft, wide - soft)]
        corners = lambda d, w: [(-d, -w + soft), (-d, w - soft), (-d + soft, w), (d - soft, w), (d, w - soft), (d, -w + soft), (d - soft, -w), (-d + soft, -w), (-d, -w + soft)]
        rows = [[spot @ Vector((h, d, w)) for d, w in corners(*size)] for h, *size in rings]
        m.grid(rows, material, smooth=False)
        for row in (rows[0], rows[-1]):
            m.face(row[:-1], [(.5, .5)] * 8, material)

    block(.5, 0, .3, .7, 4.6, 5.6, 2)
    block(3.4, 0, -.4, 2.3, 1.5, 5.2, 2)
    block(5.7, 0, 1.2, .35, 1.0, 2.6, 1, .15)
    for side in (-1, 1):
        tank = at(3.7, side * 3.9)
        m.lathe([(0, -6.7), (1.5, -6.7), (2.5, -6.2), (3.0, -5.1), (3.0, 3.0)], 28, material=0, place=tank)
        m.lathe([(3.0, 3.0), (3.05, 3.0), (3.05, 4.5), (3.0, 4.5)], 28, material=1, place=tank)
        m.lathe([(3.0, 4.5), (3.0, 5.2), (2.75, 6.4), (2.1, 7.4), (1.1, 8.0), (0, 8.2)], 28, material=0, place=tank)
        for low in (-4.2, 1.2):
            m.lathe([(3.0, low), (3.14, low + .06), (3.14, low + .7), (3.0, low + .76)], 28, material=2, smooth=False, place=tank)
        m.lathe([(.75, 7.9), (.75, 8.7), (.5, 9.0), (0, 9.0)], 12, material=3, place=tank)
        m.lathe([(1.35, -6.6), (1.35, -7.1), (1.0, -7.6), (1.35, -8.6), (2.0, -10.0), (1.82, -10.0), (1.1, -8.6), (.6, -7.7), (0, -7.7)], 24, material=3, place=tank)
        m.tube([(place @ Vector((up, -back, side * out))) for up, back, out in ((8.5, 3.7, 3.9), (8.9, 3.9, 3.0), (8.4, 4.0, 1.9), (6.6, 3.9, 1.0), (4.2, 3.8, .8))], [.38] * 5, sides=10, material=3)
        fin = [(-1.0, 6.7), (-5.2, 9.6), (-7.6, 9.6), (-5.6, 6.5)]
        for depth in (3.45, 3.95):
            m.face([place @ Vector((up, -depth, side * out)) for up, out in fin], [(.5, .5)] * 4, 1)
        for (u0, o0), (u1, o1) in zip(fin, fin[1:] + fin[:1]):
            m.face([place @ Vector((u, -d, side * o)) for u, o, d in ((u0, o0, 3.45), (u1, o1, 3.45), (u1, o1, 3.95), (u0, o0, 3.95))], [(.5, .5)] * 4, 1)
        print('nozzle', [round(v, 2) for v in tank @ Vector((0, 0, -9.6))], 'down', [round(v, 3) for v in tank.to_3x3() @ Vector((0, 0, -1))])

    bmesh.ops.remove_doubles(m.bm, verts=m.bm.verts, dist=.0005)
    bmesh.ops.recalc_face_normals(m.bm, faces=m.bm.faces)
    m.save('jetpack')


bpy.ops.wm.read_factory_settings(use_empty=True)
for build in (grenade, ice, barricade, wall, turtle, baseball, hook, barrel, bunny_ears, jester_hat, astronaut_helmet, astronaut_helmet_mask, headlamp, jetpack, money, camera, headcrab):
    if len(ONLY) == 0 or build.__name__ in ONLY:
        build()
