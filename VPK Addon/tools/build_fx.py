# generates Content/particles, Content/materials and the .vmdl files for the skill effects, run compile_hud.py afterwards
# the .fbx files come from fx_models.py
# usage: python build_fx.py [--textures]   (--textures also redraws the PNG files, needs numpy and Pillow)
# areas: CP0 = position, CP1.x = radius of the skill, CP1.y = seconds until it ends (only effects with a countdown)
# lines: CP0 = start, CP1 = end; player effects: CP0 = feet, CP3.x = strength from 0 to 1
import os
import sys

PACK = 'custom_game/jrandomskills'
CONTENT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'Content')
TEXTURE = 'materials/' + PACK + '/fx_{}.vtex'
MODEL = 'models/' + PACK + '/{}.vmdl'
HEADER = '<!-- kv3 encoding:text:version{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d} format:vpcf58:version{9bada39c-a931-42d0-abdd-e5c1b13d37a6} -->\n'
RIM = 1 / .92
SPRITES, DECALS = set(), set()
LIFE, ROTATION, SPIN, ALPHA, TRAIL = 1, 4, 5, 7, 10


class Resource(str):
    pass


def kv(v, ind=0):
    tab = '\t' * ind
    if isinstance(v, Resource):
        return f'resource:"{v}"'
    if isinstance(v, bool):
        return 'true' if v else 'false'
    if isinstance(v, str):
        return f'"{v}"'
    if isinstance(v, (int, float)):
        return repr(v)
    if isinstance(v, dict):
        return '\n' + tab + '{\n' + ''.join(f'{tab}\t{k} = {kv(x, ind + 1)}\n' for k, x in v.items()) + tab + '}'
    if v and isinstance(v[0], dict):
        return '\n' + tab + '[\n' + ''.join(tab + '\t' + kv(x, ind + 1).strip() + ',\n' for x in v) + tab + ']'
    return '[ ' + ', '.join(kv(x) for x in v) + ' ]'


def lit(v):
    return {'m_nType': 'PF_TYPE_LITERAL', 'm_flLiteralValue': float(v)}


def rnd(a, b):
    return {'m_nType': 'PF_TYPE_RANDOM_UNIFORM', 'm_flRandomMin': float(a), 'm_flRandomMax': float(b), 'm_nRandomMode': 'PF_RANDOM_MODE_CONSTANT'}


def radius(k=1.0):
    return {'m_nType': 'PF_TYPE_CONTROL_POINT_COMPONENT', 'm_nMapType': 'PF_MAP_TYPE_MULT', 'm_nControlPoint': 1, 'm_nVectorComponent': 0, 'm_flMultFactor': float(k)}


def seconds(k=1.0):
    return {**radius(k), 'm_nVectorComponent': 1}


def val(v):
    return v if isinstance(v, dict) else rnd(*v) if isinstance(v, tuple) else lit(v)


def op(name, **fields):
    return {'_class': name, **fields}


def init(field, v):
    out = op('C_INIT_InitFloat', m_InputValue=val(v))
    if field:
        out['m_nOutputField'] = field
    return out


def color(a, b=None):
    return op('C_INIT_RandomColor', m_ColorMin=list(a), m_ColorMax=list(b or a))


def offset(lo, hi=None):
    return op('C_INIT_PositionOffset', m_OffsetMin=[float(x) for x in lo], m_OffsetMax=[float(x) for x in hi or lo])


def picture(texture):
    if '/' in texture:
        return Resource(f'materials/{texture}.vtex')
    SPRITES.add(texture)
    return Resource(TEXTURE.format(texture))


def sprites(texture, size=1.0, flat=False, add=False, bright=1.0, bias=None, feather=False):
    out = op('C_OP_RenderSprites', m_flRadiusScale=val(size), m_vecTexturesInput=[{'m_hTexture': picture(texture)}])
    if flat:
        out['m_nOrientationType'] = 'PARTICLE_ORIENTATION_WORLD_Z_ALIGNED'
    if not feather:
        out['m_nFeatheringMode'] = 'PARTICLE_DEPTH_FEATHERING_OFF'
    if add:
        out['m_nOutputBlendMode'] = 'PARTICLE_OUTPUT_BLEND_MODE_ADD'
    out['m_flOverbrightFactor'] = lit(bright)
    out['m_flDiffuseAmount'] = lit(0)
    out['m_flSelfIllumAmount'] = lit(1)
    out['m_flMaxSize'] = 100.0
    if bias:
        out['m_flDepthBias'] = lit(bias)
    return out


# the box reaches (max - min) / 2 up and down from the particle, a viewer inside it does not see the decal, so its top stays below the eyes of a crouching player
def decal(texture, reach=36):
    DECALS.add(texture)
    return op('C_OP_RenderProjected', m_vecProjectedMaterials=[{'m_hMaterial': Resource(f'materials/{PACK}/decal_{texture}.vmat')}],
              m_bEnableProjectedDepthControls=True, m_flMinProjectionDepth=float(-reach), m_flMaxProjectionDepth=float(reach), m_bProjectWater=True)


FADE_END = [op('C_OP_LerpEndCapScalar', m_nFieldOutput=ALPHA, m_flOutput=0.0, m_flLerpTime=.4), op('C_OP_EndCapTimedDecay', m_flDecayTime=.45)]


def system(emit=None, inits=(), ops=(), draw=(), children=(), most=64, follow=False, tall=160.0, before=(), forces=(), wide=False):
    out = {'_class': 'CParticleSystemDefinition', 'm_nBehaviorVersion': 12, 'm_nMaxParticles': most,
           'm_BoundingBoxMin': [-400.0, -400.0, -16.0], 'm_BoundingBoxMax': [400.0, 400.0, tall]}
    if children:
        out['m_Children'] = [{'m_ChildRef': Resource(f'particles/{PACK}/{c}.vpcf')} for c in children]
    if before or wide:
        out['m_bInfiniteBounds'] = True
    if before:
        out['m_PreEmissionOperators'] = list(before)
    if forces:
        out['m_ForceGenerators'] = list(forces)
    if emit:
        out['m_Emitters'] = [emit]
        out['m_Initializers'] = list(inits)
        out['m_Operators'] = list(ops) + ([op('C_OP_PositionLock')] if follow else []) + FADE_END
        out['m_Renderers'] = list(draw)
    return out


def once(count=1):
    return op('C_OP_InstantaneousEmitter', m_nParticlesToEmit=val(count))


def steady(rate, stop=0):
    return op('C_OP_ContinuousEmitter', m_flEmitRate=val(rate), **({'m_flEmissionDuration': lit(stop)} if stop else {}))


def pulse(field, amount, hz):
    return op('C_OP_OscillateScalar', m_nField=field, m_RateMin=-amount, m_RateMax=-amount, m_FrequencyMin=hz, m_FrequencyMax=hz,
              m_bProportional=False, m_bProportionalOp=False, m_flStartTime_min=0.0, m_flStartTime_max=0.0, m_flEndTime_min=9999.0, m_flEndTime_max=9999.0)


def ground(texture, tint, size=RIM, z=2.0, alpha=1.0, spin=0, fade=.25, bright=None, ops=(), life=None, follow=False, turn=0, children=(), wide=False):
    # a decal follows the terrain but is lit by the map, a sprite (bright is set) glows but stays flat
    inits = [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, z if bright else -4)), init(0, radius(size)), init(ALPHA, alpha), color(tint), init(ROTATION, turn)]
    run = [op('C_OP_FadeIn', m_flFadeInTimeMin=fade, m_flFadeInTimeMax=fade, m_bProportional=False)] if fade else []
    if spin:
        inits.append(init(SPIN, spin))
        run.append(op('C_OP_SpinUpdate'))
    if life:
        inits.append(init(LIFE, life))
        run.append(op('C_OP_Decay'))
    return system(once(), inits, run + list(ops), [sprites(texture, flat=True, bright=bright, bias=6.0) if bright else decal(texture)], children, most=1, follow=follow, wide=wide)


def rise(speed, inward=0.0, drag=0.0, gravity=0.0):
    return op('C_OP_BasicMovement', m_Gravity=[0.0, 0.0, float(gravity)], m_fDrag=float(drag))


def disc(lo, hi, out=(0, 0), up=(0, 0)):
    return op('C_INIT_CreateWithinSphereTransform', m_fRadiusMin=radius(lo), m_fRadiusMax=radius(hi), m_vecDistanceBias=[1.0, 1.0, 0.0],
              m_fSpeedMin=radius(out[0]), m_fSpeedMax=radius(out[1]),
              m_LocalCoordinateSystemSpeedMin=[0.0, 0.0, float(up[0])], m_LocalCoordinateSystemSpeedMax=[0.0, 0.0, float(up[1])])


def edge(count, out=0.0, up=(0, 0), at=1.0):
    return op('C_INIT_RingWave', m_flInitialRadius=radius(at), m_flThickness=lit(0), m_bEvenDistribution=bool(count), m_flParticlesPerOrbit=lit(count or -1),
              m_flInitialSpeedMin=radius(out), m_flInitialSpeedMax=radius(out))


def orbit(rate):
    return op('C_OP_MovementRotateParticleAroundAxis', m_vecRotAxis={'m_nType': 'PVEC_TYPE_LITERAL', 'm_vLiteralValue': [0.0, 0.0, 1.0]}, m_flRotRate=val(rate))


def model(name, size=1.0):
    return [op('C_OP_RenderModels', m_ModelList=[{'m_model': Resource(MODEL.format(name))}], m_flRadiusScale=lit(size), m_bDisableShadows=True, m_bIgnoreNormal=True)]


def breathe(start, end):
    return [op('C_OP_FadeInSimple', m_flFadeInTime=start), op('C_OP_FadeOutSimple', m_flFadeOutTime=end)]


def grow(a, b):
    return op('C_OP_InterpolateRadius', m_flStartScale=float(a), m_flEndScale=float(b))


def motes(texture, rate, size, life, spawn, tint, alpha=(.6, 1), z=(4, 4), ops=(), spin=None, add=True, bright=1.5, most=64, fades=(.2, .5), children=(), draw=None):
    inits = [spawn, offset((0, 0, z[0]), (0, 0, z[1])), init(0, size), init(LIFE, life), init(ALPHA, alpha), color(*tint)]
    if spin:
        inits += [init(ROTATION, (0, 360)), init(SPIN, spin)]
        ops = [op('C_OP_SpinUpdate'), *ops]
    return system(steady(rate), inits, [op('C_OP_BasicMovement'), op('C_OP_Decay'), *breathe(*fades), *ops],
                  draw or [sprites(texture, add=add, bright=bright)], children, most=most)


def streaks(texture, length, bright, width):
    return [op('C_OP_RenderTrails', m_flRadiusScale=lit(width), m_flMaxLength=90.0, m_flMinLength=2.0, m_flLengthScale=length,
               m_vecTexturesInput=[{'m_hTexture': picture(texture)}], m_nOutputBlendMode='PARTICLE_OUTPUT_BLEND_MODE_ADD',
               m_flOverbrightFactor=lit(bright), m_flDiffuseAmount=lit(0), m_flSelfIllumAmount=lit(1), m_nFeatheringMode='PARTICLE_DEPTH_FEATHERING_OFF')]


def strength(k=1.0):
    return {**radius(k), 'm_nControlPoint': 3}


def span(k=1.0):
    return {**radius(k), 'm_nControlPoint': 2}


MEASURE = [op('C_OP_DistanceBetweenCPsToCP', m_nEndCP=1, m_nOutputCP=2, m_flInputMin=0.0, m_flInputMax=2000.0, m_flOutputMin=.02, m_flOutputMax=1.0)]
NOCOPY = {'m_nStartControlPointNumber': 0, 'm_nEndControlPointNumber': 1}


def along(count, **path):
    return op('C_INIT_CreateSequentialPathV2', m_flNumToAssign=val(count), m_PathParams={**NOCOPY, **path})


def drift(lo, hi, scale=.02):
    return op('C_INIT_InitialVelocityNoise', m_vecOutputMin=[float(x) for x in lo], m_vecOutputMax=[float(x) for x in hi], m_flNoiseScaleLoc=scale, m_flNoiseScale=1.0)


def body(texture, rate, size, life, tint, box=(12, 12), z=(8, 64), up=(0, 0), out=(0, 0), alpha=(.6, 1), spin=None, gravity=0, drag=0, ops=(), extra=(), draw=None, most=48, fades=(.2, .5),
         add=False, bright=1.0, lock=False, children=()):
    inits = [op('C_INIT_CreateWithinSphereTransform', m_fRadiusMin=lit(box[0] if box[0] != box[1] else 0), m_fRadiusMax=lit(box[1]), m_vecDistanceBias=[1.0, 1.0, 0.0], m_fSpeedMin=lit(out[0]), m_fSpeedMax=lit(out[1]),
                m_LocalCoordinateSystemSpeedMin=[0.0, 0.0, float(up[0])], m_LocalCoordinateSystemSpeedMax=[0.0, 0.0, float(up[1])]),
             offset((0, 0, z[0]), (0, 0, z[1])), init(0, size), init(LIFE, life), init(ALPHA, alpha), color(*tint), *extra]
    run = [rise(0, drag=drag, gravity=gravity), op('C_OP_Decay'), *breathe(*fades), *ops]
    if spin:
        inits += [init(ROTATION, (0, 360)), init(SPIN, spin)]
        run.append(op('C_OP_SpinUpdate'))
    return system(rate if isinstance(rate, dict) and '_class' in rate else steady(rate), inits, run, draw or [sprites(texture, add=add, bright=bright)], children, most=most, follow=lock)


def smoke(sheet='particle/smoke1/smoke1', bright=1.0, near=(.16, .34)):
    return [{**sprites(sheet, feather=True), 'm_flDiffuseAmount': lit(.75), 'm_flSelfIllumAmount': lit(.25), 'm_flOverbrightFactor': lit(bright), 'm_flAnimationRate': 1.0,
             'm_flStartFadeSize': lit(near[0]), 'm_flEndFadeSize': lit(near[1])}]


def near(renderer, start, end):
    return {**renderer, 'm_flStartFadeSize': lit(start), 'm_flEndFadeSize': lit(end)}


# scales a field from the first to the last particle of a line
def taper(field, *points):
    spline = [{'x': float(x), 'y': float(y), 'm_flSlopeIncoming': 0.0, 'm_flSlopeOutgoing': 0.0} for x, y in points]
    tangents = [{'m_nIncomingTangent': 'CURVE_TANGENT_SPLINE', 'm_nOutgoingTangent': 'CURVE_TANGENT_SPLINE'} for _ in points]
    out = init(field, {'m_nType': 'PF_TYPE_PARTICLE_NUMBER_NORMALIZED', 'm_nMapType': 'PF_MAP_TYPE_CURVE',
                       'm_Curve': {'m_spline': spline, 'm_tangents': tangents, 'm_vDomainMins': [0.0, 0.0], 'm_vDomainMaxs': [1.0, 1.0]}})
    return {**out, 'm_nSetMethod': 'PARTICLE_SET_SCALE_INITIAL_VALUE'}


def ribbon(texture, length, width):
    return [near(op('C_OP_RenderRopes', m_vecTexturesInput=[{'m_hTexture': picture(texture)}], m_flTextureVWorldSize=lit(length), m_flRadiusScale=lit(width), m_flMaxSize=100.0,
                    m_flSelfIllumAmount=lit(.7), m_flDiffuseAmount=lit(.3), m_nFeatheringMode='PARTICLE_DEPTH_FEATHERING_OFF'), 50, 100)]


# a ribbon left behind by a moving player
def wind(at, size, children=(), seconds=.38):
    return system(steady(64, seconds), [op('C_INIT_CreateWithinSphereTransform'), op('C_INIT_PositionOffset', m_OffsetMin=[float(x) for x in at], m_OffsetMax=[float(x) for x in at], m_bLocalCoords=True),
                                    init(0, size), init(LIFE, .62), init(ALPHA, .6), color(SNOW), drift((-14, -14, -10), (14, 14, 16), .012)],
                  [rise(0, drag=.02), op('C_OP_Decay'), *breathe(.12, .8), grow(1, .25)], ribbon('trail', 170, 1), children, most=32 if seconds else 48)


# a flame out of one nozzle of the jetpack, CP0 is the c4 attachment of the player: x is up, y is forward, z is left
def jet(side, texture, rate, size, life, tint, speed, draw=None, ops=(), extra=(), **more):
    out = system(steady(rate), [op('C_INIT_CreateWithinSphereTransform', m_fRadiusMax=lit(.6), m_LocalCoordinateSystemSpeedMin=[v * speed[0] for v in EXHAUST], m_LocalCoordinateSystemSpeedMax=[v * speed[1] for v in EXHAUST]),
                                op('C_INIT_PositionOffset', m_OffsetMin=list(NOZZLES[side]), m_OffsetMax=list(NOZZLES[side]), m_bLocalCoords=True), init(0, size), init(LIFE, life), init(ALPHA, (.7, 1)), color(*tint),
                                init(ROTATION, (0, 360)), *extra],
                 [rise(0, drag=.04), op('C_OP_Decay'), *ops], draw or [sprites(texture, add=True, bright=2.4)], **more)
    return out


def cable(material, thick, repeats):
    return [op('C_OP_RenderCables', m_flRadiusScale=lit(thick), m_hMaterial=Resource(f'materials/{PACK}/{material}.vmat'), m_nTextureRepetitionMode='TEXTURE_REPETITION_PATH',
               m_flTextureRepeatsPerSegment=repeats, m_nMinTesselation=2, m_nMaxTesselation=4, m_nRoundness=2, m_LightingTransform={'m_nType': 'PT_TYPE_INVALID'})]


NOZZLES = [(-11.1, -5.2, 3.1), (-11.2, 2.6, 3.3)]
EXHAUST = (-.98, -.02, .2)
FIRE_TRAIL = [{**ribbon('trail', 120, 1)[0], 'm_nOutputBlendMode': 'PARTICLE_OUTPUT_BLEND_MODE_ADD', 'm_flOverbrightFactor': lit(2.2), 'm_flSelfIllumAmount': lit(1), 'm_flDiffuseAmount': lit(0)}]
LIGHT_LINE = [{**ribbon('trail', 170, 1)[0], 'm_nOutputBlendMode': 'PARTICLE_OUTPUT_BLEND_MODE_ADD', 'm_flOverbrightFactor': lit(2), 'm_flSelfIllumAmount': lit(1), 'm_flDiffuseAmount': lit(0)}]
SHEET = op('C_INIT_RandomSequence', m_nSequenceMax=5)
ROPE = {'m_flMidPoint': .5, 'm_vMidPointOffset': [0.0, 0.0, -5.0], 'm_vStartPointOffset': [0.0, 0.0, 44.0]}
BOND = {'m_flMidPoint': .5, 'm_vMidPointOffset': [0.0, 0.0, -3.0], 'm_vStartPointOffset': [0.0, 0.0, 42.0]}
RED, HOT = (255, 34, 22), (255, 92, 60)
VIOLET, LILAC = (138, 70, 255), (214, 170, 255)
TEAL, MINT = (60, 214, 190), (180, 255, 236)
ICE, SNOW = (150, 214, 255), (236, 248, 255)
AMBER, GOLD = (255, 150, 26), (255, 206, 110)
VOLT, SPARK = (92, 150, 255), (206, 226, 255)
EMBER = (255, 120, 30)
SKY, FROSTED = (70, 170, 255), (190, 232, 255)
ROT, SLIME, SICK = (58, 78, 30), (120, 220, 40), (150, 190, 70)
GRAPE, HARLEQUIN = (150, 40, 220), (255, 196, 30)
HEAL, LEAF = (50, 235, 95), (170, 255, 190)
TOXIC, HAZE = (200, 50, 255), (240, 160, 255)
SOUL, GHOST = (120, 220, 255), (225, 248, 255)

SYSTEMS = {
    'airstrike_aim': ground('reticle', RED, fade=.1, follow=True),
    'airstrike': ground('zone', RED, fade=.35, ops=[pulse(ALPHA, .5, 1.0)], children=('airstrike_cross', 'airstrike_count')),
    'airstrike_cross': ground('cross', RED, size=.62, fade=.12),
    'airstrike_count': ground('ring', HOT, z=4, fade=.1, bright=2, life=seconds(), ops=[grow(1, .02)]),

    'magnetic': ground('swirl', VIOLET, size=1.0, spin=-150, alpha=.95, fade=.5, children=('magnetic_edge', 'magnetic_hole', 'magnetic_pull', 'magnetic_dust')),
    'magnetic_edge': ground('fill', VIOLET, fade=.5, alpha=.7),
    'magnetic_hole': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 16)), init(0, 17), init(ALPHA, 1), color((255, 255, 255))],
                            [op('C_OP_FadeIn', m_flFadeInTimeMin=.4, m_flFadeInTimeMax=.4, m_bProportional=False)], [near(sprites('hole', bright=1.5), .35, .7)], most=1),
    'magnetic_pull': system(steady(1.4), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 3)), init(0, radius(RIM)), init(LIFE, 1.5), init(ALPHA, .8), color(LILAC)],
                            [op('C_OP_Decay'), *breathe(.35, .2), grow(1, .06)], [sprites('ring', flat=True, bright=1.2, bias=6.0)], most=6),
    'magnetic_dust': motes('dot', 40, (3, 6), 1.05, edge(0, out=-.86, at=.98), (VIOLET, LILAC), z=(4, 40), ops=[orbit(-95)], fades=(.25, .15), draw=streaks('dot', 1.2, 2.5, .4)),

    'gravity': ground('fill', TEAL, fade=.3, children=('gravity_lift', 'gravity_arrows', 'gravity_motes')),
    'gravity_lift': system(steady(1.1), [op('C_INIT_CreateWithinSphereTransform', m_LocalCoordinateSystemSpeedMin=[0.0, 0.0, 34.0], m_LocalCoordinateSystemSpeedMax=[0.0, 0.0, 34.0]),
                                         init(0, radius(RIM)), init(LIFE, 2.6), init(ALPHA, .75), color(TEAL)],
                           [op('C_OP_BasicMovement'), op('C_OP_Decay'), *breathe(.12, .7), grow(1, .72)], [sprites('ring', flat=True, bright=1.2)], most=5),
    'gravity_arrows': motes('chevron', 7, (6, 9), (1.6, 2.2), disc(.12, .9, up=(26, 40)), (TEAL, MINT), z=(8, 20), add=False, bright=1.3, most=20),
    'gravity_motes': motes('dot', 24, (2, 4), (1.6, 2.6), disc(0, .97, up=(24, 62)), (TEAL, MINT), z=(2, 10), most=64),

    'frozen': ground('frost', ICE, alpha=.8, fade=.8, children=('frozen_chill', 'frozen_snow', 'frozen_mist', 'frozen_ice')),
    'frozen_chill': ground('fill', SKY, fade=.8, alpha=.8, ops=[pulse(ALPHA, .2, .8)]),
    'frozen_snow': motes('flake', 20, (1.8, 4.2), (2.2, 3.4), disc(.05, .95, up=(-20, -34)), (ICE, SNOW), z=(70, 104), spin=(-90, 90), add=False, bright=1.4, most=72),
    'frozen_mist': motes('puff', 9, (34, 58), (2.0, 3.2), disc(.1, .8, out=(.02, .10)), (ICE, SNOW), alpha=(.14, .26), z=(8, 16), spin=(-20, 20), add=False, bright=1.0, most=30, fades=(.4, .6)),
    'frozen_ice': system(once(), [op('C_INIT_CreateWithinSphereTransform'), init(0, 1), init(LIFE, 60), color((255, 255, 255))], [op('C_OP_InterpolateRadius', m_flStartScale=.02, m_flEndScale=1.0, m_flEndTime=.012, m_flBias=.75)], model('ice_crystals'), most=1),

    'breach': ground('hexes', AMBER, fade=.35, spin=6, children=('breach_wave', 'breach_wall', 'breach_sparks')),
    'breach_wave': system(steady(.8), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 3)), init(0, radius(RIM)), init(LIFE, 1.25), init(ALPHA, .9), color(GOLD)],
                          [op('C_OP_Decay'), *breathe(.05, .6), grow(.05, 1)], [sprites('ring', flat=True, bright=1.4, bias=6.0)], most=4),
    'breach_wall': system(once(), [op('C_INIT_CreateWithinSphereTransform'), init(0, radius(.01)), init(ALPHA, 1), color((255, 255, 255))], [], model('breach_wall'), most=1),
    'breach_sparks': motes('dot', 26, (1.6, 3.0), (.7, 1.3), edge(0, at=.99), (AMBER, GOLD), z=(2, 34), most=48),

    'storm': ground('arcs', VOLT, alpha=.8, fade=.3, children=('storm_arcs', 'storm_field', 'storm_cloud', 'storm_flash')),
    'storm_arcs': system(steady(13), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 3)), init(0, radius(RIM)), init(LIFE, (.06, .16)), init(ALPHA, (.5, 1)), init(ROTATION, (0, 360)), color(VOLT, SPARK)],
                         [op('C_OP_Decay'), *breathe(.05, .4)], [sprites('arcs', flat=True, bright=2.4, bias=6.0)], most=4),
    'storm_field': ground('fill', VOLT, alpha=.6, fade=.5),
    'storm_cloud': motes('puff', 9, (46, 78), (2.4, 3.4), disc(.02, .5), ((34, 40, 60), (78, 88, 122)), alpha=(.55, .85), z=(150, 176), spin=(-16, 16), add=False, bright=1.0, most=30, fades=(.35, .5)),
    'storm_flash': motes('dot', 2.2, (50, 90), (.08, .2), disc(0, .4), (VOLT, SPARK), alpha=(.35, .7), z=(150, 176), most=6, bright=2),

    'firerain': ground('scorch', (255, 255, 255), fade=.3, ops=[pulse(ALPHA, .4, 1.6)], children=('firerain_ring', 'firerain_fall', 'firerain_sparks')),
    'firerain_ring': ground('fill', EMBER, fade=.15),
    'firerain_fall': motes('dot', 34, (6, 10), (.5, .62), disc(.05, .95, up=(-300, -350)), (EMBER, GOLD), z=(170, 200), most=32, fades=(.2, .1), draw=streaks('dot', 1.1, 5, .32)),
    'firerain_sparks': motes('dot', 34, (1.4, 3), (.6, 1.3), disc(.05, .95, up=(30, 90)), (EMBER, GOLD), z=(2, 6), most=48, bright=3),

    'heal': ground('fill', HEAL, fade=.5, alpha=.9, follow=True, ops=[pulse(ALPHA, .3, .7)], children=('heal_plus', 'heal_motes')),
    'heal_plus': motes('plus', 9, (3.2, 6), (1.6, 2.6), disc(.1, .95, up=(26, 48)), (HEAL, LEAF), z=(8, 40), add=False, bright=1.5, most=28, fades=(.15, .5)),
    'heal_motes': motes('dot', 16, (1.4, 2.8), (1.4, 2.4), disc(0, .95, up=(20, 60)), (HEAL, LEAF), z=(2, 12), most=40),
    'heal_chicken': ground('fill', HEAL, fade=.5, alpha=.8, follow=True, ops=[pulse(ALPHA, .3, .7)], children=('heal_chicken_plus',)),
    'heal_chicken_plus': motes('plus', 3, (1.1, 2), (.9, 1.4), disc(.1, .6, up=(12, 22)), (HEAL, LEAF), z=(8, 18), add=False, bright=1.5, most=6, fades=(.15, .5), ops=[op('C_OP_PositionLock')]),
    'heal_tick': body('plus', once(4), (2.4, 4.0), (.5, .8), (HEAL, LEAF), box=(10, 18), z=(6, 30), up=(34, 60), bright=1.6, most=4, fades=(.08, .5)),
    'toxic': ground('fill', TOXIC, fade=.5, alpha=.9, ops=[pulse(ALPHA, .3, .7)], children=('toxic_skulls', 'toxic_bubbles')),
    'toxic_skulls': motes('skull', 5, (5, 9), (1.8, 2.8), disc(.1, .95, up=(20, 38)), (TOXIC, HAZE), z=(20, 60), add=False, bright=1.3, most=18, fades=(.2, .5)),
    'toxic_bubbles': motes('dot', 20, (1.6, 4), (1.2, 2.2), disc(0, .97, up=(16, 50)), (TOXIC, HAZE), z=(2, 12), most=48),

    'blink': body('dot', once(26), (1.4, 3.2), (.35, .8), (LILAC, SNOW), box=(14, 17), z=(4, 70), up=(30, 130), alpha=(.8, 1), draw=streaks('dot', .9, 3, .5), most=26, fades=(.05, .5),
                  children=('blink_ring', 'blink_column', 'blink_smoke')),
    'blink_ring': system(once(3), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 4), (0, 0, 66)), init(0, (30, 44)), init(LIFE, (.28, .45)), init(ALPHA, .9), color(VIOLET, LILAC)],
                         [op('C_OP_Decay'), *breathe(.05, .6), grow(1.25, .15)], [sprites('ring', flat=True, bright=2)], most=3),
    'blink_column': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 38)), init(0, 62), init(LIFE, .3), init(ALPHA, .55), color(VIOLET)],
                           [op('C_OP_Decay'), *breathe(.1, .7), grow(.7, 1.1)], [sprites('dot', add=True, bright=2)], most=1),
    'blink_smoke': body('', once(7), (12, 20), (.7, 1.3), ((120, 90, 170), (170, 150, 210)), box=(0, 12), z=(6, 60), out=(10, 34), alpha=(.18, .34), spin=(-40, 40), drag=.06, ops=[grow(.7, 1.9)], extra=[SHEET], draw=smoke(), most=7, fades=(.1, .7)),

    'blink_in': body('dot', once(34), (1.3, 3.0), (.35, .7), (LILAC, SNOW), box=(16, 20), z=(2, 24), out=(120, 260), up=(10, 90), gravity=-160, drag=.05, alpha=(.8, 1), draw=streaks('dot', .5, 3, .5), most=34, fades=(.02, .6),
                     children=('blink_in_wave', 'blink_in_fall', 'blink_in_mark', 'blink_smoke')),
    'blink_in_wave': system(once(2), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 3), (0, 0, 9)), init(0, (74, 96)), init(LIFE, (.45, .7)), init(ALPHA, 1), color(VIOLET, LILAC)],
                            [op('C_OP_Decay'), *breathe(.02, .7), op('C_OP_InterpolateRadius', m_flStartScale=.12, m_flEndScale=1.0, m_flBias=.75)], [sprites('ring', flat=True, bright=2.2, bias=6.0)], most=2),
    'blink_in_fall': body('dot', once(22), (1.8, 3.4), (.22, .34), (VIOLET, LILAC), box=(12, 18), z=(110, 190), up=(-420, -560), alpha=(.8, 1), draw=streaks('dot', 1.4, 3, .5), most=22, fades=(.05, .2)),
    'blink_in_mark': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, -4)), init(0, 52), init(LIFE, 1.2), init(ALPHA, 1), init(SPIN, 260), color(VIOLET)],
                            [op('C_OP_Decay'), op('C_OP_SpinUpdate'), *breathe(.03, .6), grow(1.1, .75)], [decal('swirl')], most=1),

    'dash': wind((0, 0, 40), 5.5, children=('dash_low', 'dash_left', 'dash_right', 'dash_streaks', 'dash_ring')),
    'dash_low': wind((0, 0, 12), 4.5),
    'dash_left': wind((0, 13, 56), 3.5),
    'dash_right': wind((0, -13, 26), 3.5),
    'dash_streaks': body('dot', steady(90, .3), (1.0, 2.2), (.22, .45), (SNOW, (200, 226, 244)), box=(8, 26), z=(4, 68), alpha=(.45, .8), extra=[op('C_INIT_InheritVelocity', m_flVelocityScale=.35)], draw=[near(*streaks('dot', .35, 1.6, .45), .012, .03)], most=30, fades=(.1, .6)),
    'dash_ring': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 6)), init(0, 46), init(LIFE, .4), init(ALPHA, .7), color(SNOW)],
                        [op('C_OP_Decay'), *breathe(.02, .75), op('C_OP_InterpolateRadius', m_flStartScale=.2, m_flEndScale=1.0, m_flBias=.75)], [sprites('ring', flat=True, bright=1.3)], ('dash_puff',), most=1),
    'dash_puff': body('', once(9), (9, 16), (.45, .9), ((196, 204, 212), (232, 236, 240)), box=(4, 16), z=(0, 12), out=(40, 110), alpha=(.2, .38), spin=(-60, 60), drag=.09, ops=[grow(.6, 1.8)], extra=[SHEET], draw=smoke(), most=9, fades=(.05, .75)),

    'aura_push': wind((10, 10, 58), 6.5, children=('push_left', 'push_low', 'push_back', 'push_streaks', 'push_wave', 'push_puff'), seconds=0),
    'push_left': wind((-10, 10, 20), 5.5, seconds=0),
    'push_low': wind((10, -10, 32), 5.5, seconds=0),
    'push_back': wind((-10, -10, 48), 6.5, seconds=0),
    'push_streaks': body('dot', 70, (1.0, 2.2), (.22, .45), (SNOW, (200, 226, 244)), box=(8, 26), z=(4, 68), alpha=(.45, .8), extra=[op('C_INIT_InheritVelocity', m_flVelocityScale=.35)], draw=[near(*streaks('dot', .35, 1.6, .45), .012, .03)], most=30, fades=(.1, .6)),
    'push_wave': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 6)), init(0, 64), init(LIFE, .45), init(ALPHA, .8), color(SNOW)],
                        [op('C_OP_Decay'), *breathe(.02, .75), op('C_OP_InterpolateRadius', m_flStartScale=.2, m_flEndScale=1.0, m_flBias=.75)], [sprites('ring', flat=True, bright=1.3)], most=1),
    'push_puff': body('', once(10), (10, 18), (.45, .9), ((196, 204, 212), (232, 236, 240)), box=(4, 18), z=(0, 14), out=(50, 130), alpha=(.22, .4), spin=(-60, 60), drag=.09, ops=[grow(.6, 1.9)], extra=[SHEET], draw=smoke(), most=10, fades=(.05, .75)),

    'aura_jetpack': jet(0, 'dot', 60, (1.7, 2.5), (.05, .09), ((255, 226, 170), SNOW), (110, 170), ops=[op('C_OP_PositionLock'), grow(1, .35)], most=8, children=('jet_core', 'jet_fire_left', 'jet_fire_right', 'jet_embers', 'jet_smoke')),
    'jet_core': jet(1, 'dot', 60, (1.7, 2.5), (.05, .09), ((255, 226, 170), SNOW), (110, 170), ops=[op('C_OP_PositionLock'), grow(1, .35)], most=8),
    'jet_fire_left': jet(0, 'flame', 110, (6, 10), (.3, .52), ((255, 84, 16), (255, 180, 60)), (90, 170), ops=[*breathe(.05, .7), grow(1, .45)], extra=[op('C_INIT_RandomYawFlip')], most=60, children=('jet_trail_left',)),
    'jet_fire_right': jet(1, 'flame', 110, (6, 10), (.3, .52), ((255, 84, 16), (255, 180, 60)), (90, 170), ops=[*breathe(.05, .7), grow(1, .45)], extra=[op('C_INIT_RandomYawFlip')], most=60, children=('jet_trail_right',)),
    'jet_trail_left': jet(0, '', 64, 3.2, .5, ((255, 116, 26),), (60, 60), ops=[*breathe(.04, .9), grow(1, .2)], draw=FIRE_TRAIL, most=40),
    'jet_trail_right': jet(1, '', 64, 3.2, .5, ((255, 116, 26),), (60, 60), ops=[*breathe(.04, .9), grow(1, .2)], draw=FIRE_TRAIL, most=40),
    'jet_embers': jet(0, 'dot', 34, (.8, 1.7), (.5, 1.0), (EMBER, GOLD), (90, 220), ops=[*breathe(.02, .5)], extra=[drift((-30, -30, -20), (30, 30, 20))], draw=streaks('dot', .1, 4, .6), most=36),
    'jet_smoke': jet(1, '', 16, (6, 10), (.8, 1.3), ((70, 66, 64), (120, 114, 110)), (60, 110), ops=[*breathe(.3, .6), grow(.7, 2.2)], extra=[SHEET, init(ALPHA, (.2, .34))], draw=smoke(), most=22),

    'phoenix': system(once(), [op('C_INIT_CreateWithinSphereTransform', m_LocalCoordinateSystemSpeedMin=[0.0, 0.0, 62.0], m_LocalCoordinateSystemSpeedMax=[0.0, 0.0, 62.0]), offset((0, 0, 52)), init(0, 62), init(LIFE, 1.5), init(ALPHA, 1), color((255, 176, 62))],
                      [op('C_OP_BasicMovement', m_fDrag=.035), op('C_OP_Decay'), *breathe(.10, .45), op('C_OP_InterpolateRadius', m_flStartScale=.35, m_flEndScale=1.15, m_flBias=.8)], [sprites('phoenix', bright=2.6)],
                      ('phoenix_fire', 'phoenix_halo', 'phoenix_embers', 'phoenix_wave', 'phoenix_ash', 'phoenix_scorch'), most=1),
    'phoenix_fire': body('flame', steady(150, .6), (9, 21), (.35, .7), ((255, 72, 14), (255, 170, 52)), box=(0, 26), z=(4, 34), up=(50, 170), alpha=(.55, .95), add=True, bright=2.2, ops=[grow(1.1, .4)], extra=[op('C_INIT_RandomYawFlip')], most=90, fades=(.15, .6)),
    'phoenix_halo': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 56)), init(0, 130), init(LIFE, .7), init(ALPHA, .6), color(EMBER)],
                           [op('C_OP_Decay'), *breathe(.05, .8), grow(.6, 1.1)], [sprites('dot', add=True, bright=2)], most=1),
    'phoenix_embers': body('dot', once(56), (1.2, 2.8), (.7, 1.5), (EMBER, GOLD), box=(4, 24), z=(6, 60), out=(30, 130), up=(70, 240), gravity=-90, drag=.03, draw=streaks('dot', .16, 4, .6), most=56, fades=(.02, .5)),
    'phoenix_wave': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 4)), init(0, 120), init(LIFE, .6), init(ALPHA, 1), color(EMBER)],
                           [op('C_OP_Decay'), *breathe(.02, .75), op('C_OP_InterpolateRadius', m_flStartScale=.1, m_flEndScale=1.0, m_flBias=.75)], [sprites('ring', flat=True, bright=3, bias=6.0)], most=1),
    'phoenix_ash': body('', once(12), (18, 30), (1.0, 1.7), ((46, 34, 30), (92, 70, 58)), box=(0, 18), z=(6, 50), out=(8, 34), up=(30, 80), alpha=(.25, .45), spin=(-40, 40), drag=.05, ops=[grow(.7, 2.0)], extra=[SHEET], draw=smoke(), most=12, fades=(.2, .7)),
    'phoenix_scorch': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, -4)), init(0, 58), init(LIFE, 1.9), init(ALPHA, 1), color((255, 255, 255)), init(ROTATION, (0, 360))],
                             [op('C_OP_Decay'), *breathe(.05, .4)], [decal('scorch')], most=1),

    'second_life': system(once(), [op('C_INIT_CreateWithinSphereTransform', m_LocalCoordinateSystemSpeedMin=[0.0, 0.0, 46.0], m_LocalCoordinateSystemSpeedMax=[0.0, 0.0, 46.0]), offset((0, 0, 46)), init(0, 26), init(LIFE, 1.5), init(ALPHA, 1), color((96, 255, 130))],
                          [op('C_OP_BasicMovement', m_fDrag=.03), op('C_OP_Decay'), *breathe(.08, .4), op('C_OP_InterpolateRadius', m_flStartScale=.3, m_flEndScale=1.0, m_flBias=.85)], [sprites('heart', bright=2.2)],
                          ('second_life_halo', 'second_life_wave', 'second_life_plus', 'second_life_rise'), most=1),
    'second_life_halo': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 50)), init(0, 90), init(LIFE, .8), init(ALPHA, .5), color(HEAL)],
                               [op('C_OP_Decay'), *breathe(.05, .8), grow(.6, 1.1)], [sprites('dot', add=True, bright=1.6)], most=1),
    'second_life_wave': system(steady(3.4, .6), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 4)), init(0, 92), init(LIFE, .8), init(ALPHA, 1), color(HEAL, LEAF)],
                               [op('C_OP_Decay'), *breathe(.02, .7), op('C_OP_InterpolateRadius', m_flStartScale=.1, m_flEndScale=1.0, m_flBias=.7)], [sprites('ring', flat=True, bright=2, bias=6.0)], most=3),
    'second_life_plus': body('plus', once(16), (3.0, 6.0), (.8, 1.5), (HEAL, LEAF), box=(8, 30), z=(6, 60), up=(30, 90), out=(4, 30), drag=.03, bright=1.6, most=16, fades=(.05, .5)),
    'second_life_rise': body('dot', once(34), (1.2, 2.6), (.5, 1.1), (HEAL, SNOW), box=(6, 26), z=(0, 40), up=(80, 220), drag=.03, draw=streaks('dot', .5, 3, .5), most=34, fades=(.04, .5)),

    'emp': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 14)), init(0, 170), init(LIFE, .5), init(ALPHA, .9), color(VOLT)],
                  [op('C_OP_Decay'), *breathe(.02, .8), op('C_OP_InterpolateRadius', m_flStartScale=.12, m_flEndScale=1.0, m_flBias=.75)], [near(sprites('shell', add=True, bright=2.6), .9, 1.6)],
                  ('emp_flash', 'emp_wave', 'emp_ground', 'emp_bolts', 'emp_sparks', 'emp_motes'), most=1),
    'emp_flash': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 20)), init(0, 210), init(LIFE, .32), init(ALPHA, .8), color(VOLT)],
                        [op('C_OP_Decay'), *breathe(.02, .9), grow(.7, 1.1)], [sprites('dot', add=True, bright=3)], most=1),
    'emp_wave': system(steady(5.5, .4), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 5)), init(0, 300), init(LIFE, .75), init(ALPHA, 1), color(VOLT, SPARK)],
                       [op('C_OP_Decay'), *breathe(.02, .7), op('C_OP_InterpolateRadius', m_flStartScale=.05, m_flEndScale=1.0, m_flBias=.7)], [sprites('ring', flat=True, bright=3, bias=6.0)], most=3),
    'emp_ground': system(steady(14, 1.0), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, -4)), init(0, (110, 230)), init(LIFE, (.08, .2)), init(ALPHA, (.6, 1)), init(ROTATION, (0, 360)), color(VOLT, SPARK)],
                         [op('C_OP_Decay'), *breathe(.05, .4)], [sprites('arcs', flat=True, bright=3, bias=6.0)], most=4),
    'emp_bolts': body('bolt', steady(46, .9), (26, 58), (.06, .15), (VOLT, SPARK), box=(0, 110), z=(8, 80), alpha=(.7, 1), spin=(-1, 1), bright=3.5, most=9, fades=(.05, .4)),
    'emp_sparks': body('dot', once(60), (1.4, 3.0), (.35, .8), (VOLT, SNOW), box=(4, 14), z=(4, 24), out=(180, 460), up=(20, 260), gravity=-520, draw=streaks('dot', .22, 5, .6), most=60, fades=(.02, .5)),
    'emp_motes': body('dot', once(30), (1.2, 2.4), (.8, 1.7), (VOLT, SPARK), box=(10, 130), z=(4, 80), up=(6, 40), add=True, bright=3, most=30, fades=(.1, .6)),

    'shield_break': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 38)), init(0, 44), init(LIFE, .4), init(ALPHA, 1), color(FROSTED)],
                           [op('C_OP_Decay'), op('C_OP_FadeOutSimple', m_flFadeOutTime=.9), grow(1, 1.35)], [sprites('shell', add=True, bright=2.5)], ('shield_shards', 'shield_sparks'), most=1),
    'shield_shards': body('shard', once(24), (3, 7.5), (.5, 1.0), (SKY, FROSTED), box=(26, 38), z=(8, 70), out=(50, 150), up=(20, 120), gravity=-420, spin=(-400, 400), bright=1.8, most=24, fades=(.02, .6)),
    'shield_sparks': body('dot', once(18), (1.2, 2.4), (.3, .6), (SKY, FROSTED), box=(24, 36), z=(10, 68), out=(160, 300), up=(-40, 120), gravity=-300, draw=streaks('dot', .5, 3, .6), most=18, fades=(.02, .5)),

    'aura_shield': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 38)), init(0, 43), init(ALPHA, .75), color(SKY)],
                          [op('C_OP_FadeIn', m_flFadeInTimeMin=.35, m_flFadeInTimeMax=.35, m_bProportional=False), pulse(ALPHA, .45, .5)], [sprites('shell', bright=1.4)], ('aura_shield_motes',), most=1, follow=True),
    'aura_shield_motes': body('shard', 3, (1.6, 3.2), (.8, 1.4), (SKY, FROSTED), box=(36, 41), z=(10, 60), up=(8, 22), bright=1.5, spin=(-60, 60), lock=True, most=8),
    'aura_godmode': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 38)), init(0, 43), init(ALPHA, 1), color(GOLD)],
                           [op('C_OP_FadeIn', m_flFadeInTimeMin=.2, m_flFadeInTimeMax=.2, m_bProportional=False), pulse(ALPHA, .35, 1.4)], [sprites('shell', bright=2.2)], ('aura_godmode_rise', 'aura_godmode_glow'), most=1, follow=True),
    'aura_godmode_rise': body('dot', 22, (1.2, 2.6), (.6, 1.1), (AMBER, GOLD), box=(10, 38), z=(0, 30), up=(50, 110), draw=streaks('dot', 1.8, 3, .5), most=30),
    'aura_godmode_glow': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 38)), init(0, 70), init(ALPHA, .28), color(AMBER)], [pulse(ALPHA, .14, .7)], [sprites('dot', add=True, bright=1.2)], most=1, follow=True),
    'aura_zombie': body('', 6, (9, 15), (1.2, 2.0), (ROT, SICK), box=(0, 12), z=(4, 58), out=(2, 9), up=(6, 18), alpha=(.22, .40), spin=(-30, 30), drag=.03, ops=[grow(.7, 1.7)], extra=[SHEET], draw=smoke(), most=16, fades=(.3, .6),
                        children=('aura_zombie_drip', 'aura_zombie_flies')),
    'aura_zombie_drip': body('dot', 7, (.8, 1.7), (.45, .7), (SLIME, SICK), box=(4, 11), z=(24, 62), gravity=-360, alpha=(.8, 1), draw=[*streaks('dot', .06, 1.1, .8)], most=8, fades=(.05, .2)),
    'aura_zombie_flies': body('fly', 5, (.9, 1.4), (1.2, 2.2), ((14, 14, 10), (34, 36, 20)), box=(9, 17), z=(56, 82), up=(-8, 8), alpha=(.9, 1), spin=(-260, 260), ops=[orbit((-320, 320))], lock=True, most=12),
    'aura_jester': body('scrap', 7, (1.5, 2.6), (1.0, 1.7), (GRAPE, (210, 120, 255)), box=(4, 16), z=(50, 80), out=(6, 26), up=(20, 60), gravity=-90, drag=.05, spin=(-420, 420), bright=1.2, most=16, children=('aura_jester_gold', 'aura_jester_stars')),
    'aura_jester_gold': body('scrap', 7, (1.5, 2.6), (1.0, 1.7), (HARLEQUIN, (120, 230, 90)), box=(4, 16), z=(50, 80), out=(6, 26), up=(20, 60), gravity=-90, drag=.05, spin=(-420, 420), bright=1.2, most=16),
    'aura_jester_stars': body('plus', 3, (1.4, 2.6), (.4, .8), (HARLEQUIN, SNOW), box=(12, 24), z=(20, 78), add=True, bright=2.5, spin=(-200, 200), most=6),
    'aura_adrenaline': body('dot', strength(46), (1.6, 3.2), (.28, .5), ((70, 220, 255), (225, 255, 160)), box=(6, 17), z=(0, 60), up=(70, 170), bright=1.6, extra=[op('C_INIT_InheritVelocity', m_flVelocityScale=.45)], draw=streaks('dot', 2.2, 3, .45), most=40, fades=(.1, .6),
                            children=('aura_adrenaline_spark', 'aura_adrenaline_pulse')),
    'aura_adrenaline_pulse': system(steady(strength(3)), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 3)), init(0, 34), init(LIFE, .7), init(ALPHA, .8), color((70, 220, 255), (150, 245, 230))],
                                    [op('C_OP_Decay'), *breathe(.1, .6), grow(.25, 1.1)], [sprites('ring', flat=True, bright=1.8)], most=4, follow=True),
    'aura_adrenaline_spark': body('dot', strength(12), (1.4, 2.6), (.3, .6), ((70, 220, 255), SNOW), box=(6, 15), z=(0, 10), up=(20, 60), add=True, bright=2.5, most=10),
    'aura_berserker': body('flame', strength(26), (7, 13), (.35, .65), ((255, 60, 14), (255, 140, 40)), box=(3, 13), z=(10, 58), up=(40, 90), alpha=(.45, .85), add=True, bright=1.8, ops=[grow(1.1, .45)], extra=[op('C_INIT_RandomYawFlip')], lock=True, most=26, fades=(.25, .6),
                           children=('aura_berserker_embers', 'aura_berserker_smoke')),
    'aura_berserker_embers': body('dot', strength(30), (.8, 1.8), (.5, 1.1), (EMBER, GOLD), box=(4, 16), z=(4, 60), up=(50, 130), out=(4, 22), draw=streaks('dot', .1, 4, .6), most=34),
    'aura_berserker_smoke': body('', strength(7), (8, 13), (.7, 1.2), ((30, 12, 10), (66, 30, 24)), box=(0, 9), z=(40, 74), up=(26, 48), alpha=(.25, .45), spin=(-30, 30), ops=[grow(.8, 1.8)], extra=[SHEET], draw=smoke(), most=10, fades=(.3, .6)),
    'aura_punisher': body('flame', strength(28), (7, 13), (.35, .65), ((255, 176, 0), (255, 226, 70)), box=(3, 13), z=(10, 58), up=(40, 90), alpha=(.45, .85), add=True, bright=1.8, ops=[grow(1.1, .45)], extra=[op('C_INIT_RandomYawFlip')], lock=True, most=28, fades=(.25, .6),
                          children=('aura_punisher_embers', 'aura_punisher_bolts')),
    'aura_punisher_embers': body('dot', strength(30), (.8, 1.8), (.5, 1.1), ((255, 196, 30), (255, 244, 170)), box=(4, 16), z=(4, 60), up=(50, 130), out=(4, 22), draw=streaks('dot', .1, 4, .6), most=34),
    'aura_punisher_bolts': body('bolt', strength(7), (7, 13), (.1, .2), ((255, 214, 40), (255, 250, 200)), box=(9, 17), z=(12, 64), alpha=(.6, 1), add=True, bright=2.6, spin=(-60, 60), lock=True, most=4, fades=(.1, .4)),
    'aura_regeneration': body('flame', strength(18), (8, 14), (.5, .9), ((24, 190, 70), (90, 255, 130)), box=(4, 14), z=(4, 48), up=(28, 62), alpha=(.28, .6), add=True, bright=1.5, ops=[grow(1.1, .5)], extra=[op('C_INIT_RandomYawFlip')], lock=True, most=20, fades=(.3, .6),
                              children=('aura_regeneration_plus', 'aura_regeneration_motes')),
    'aura_regeneration_plus': body('plus', strength(7), (3.2, 5.4), (.8, 1.3), (HEAL, LEAF), box=(11, 20), z=(8, 56), up=(26, 52), alpha=(.8, 1), add=True, bright=2.2, lock=True, most=12, fades=(.2, .4)),
    'aura_regeneration_motes': body('dot', strength(20), (.8, 1.7), (.6, 1.2), (HEAL, LEAF), box=(6, 18), z=(0, 50), up=(34, 80), draw=streaks('dot', .1, 3.5, .6), most=26),

    'aura_poison': body('bubble', 13, (1.5, 4.4), (.8, 1.3), ((96, 230, 40), (190, 255, 90)), box=(5, 15), z=(12, 52), out=(0, 5), up=(12, 32), alpha=(.75, 1), bright=1.5, ops=[grow(.45, 1.15)], lock=True, most=18, fades=(.15, .12),
                        children=('aura_poison_drops', 'aura_poison_haze')),
    'aura_poison_drops': body('dot', 8, (.8, 1.6), (.4, .7), (SLIME, (190, 255, 90)), box=(4, 13), z=(20, 66), up=(10, 40), gravity=-200, alpha=(.8, 1), add=True, bright=2, most=8, fades=(.05, .3)),
    'aura_poison_haze': body('', 4, (9, 14), (1.1, 1.7), ((60, 130, 30), (120, 190, 60)), box=(0, 10), z=(14, 58), up=(8, 20), alpha=(.10, .20), spin=(-30, 30), ops=[grow(.7, 1.6)], extra=[SHEET], draw=smoke(), lock=True, most=8, fades=(.3, .6)),

    'deathbomb': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 5)), init(0, radius(RIM)), init(LIFE, .55), init(ALPHA, 1), color(RED)],
                        [op('C_OP_Decay'), *breathe(.02, .35), op('C_OP_InterpolateRadius', m_flStartScale=.04, m_flEndScale=1.0, m_flBias=.7)], [sprites('ring', flat=True, bright=3, bias=6.0)],
                        ('deathbomb_zone', 'deathbomb_edge', 'deathbomb_glow', 'deathbomb_embers'), most=1, wide=True),
    'deathbomb_zone': ground('fill', RED, alpha=.26, fade=.12, life=1.4, ops=[op('C_OP_FadeOutSimple', m_flFadeOutTime=.7)], wide=True),
    'deathbomb_edge': ground('ring', HOT, z=5, fade=.3, bright=2, life=1.4, ops=[op('C_OP_FadeOutSimple', m_flFadeOutTime=.6)], wide=True),
    'deathbomb_glow': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 30)), init(0, 240), init(LIFE, .4), init(ALPHA, .7), color(RED)],
                             [op('C_OP_Decay'), *breathe(.02, .85), grow(.5, 1.1)], [sprites('dot', add=True, bright=2.5)], most=1),
    'deathbomb_embers': body('dot', once(70), (1.6, 3.4), (.5, 1.1), (RED, EMBER), box=(6, 30), z=(4, 40), out=(260, 620), up=(30, 260), gravity=-420, drag=.03, draw=streaks('dot', .2, 5, .6), most=70, fades=(.02, .5)),

    'bond': system(once(24), [along(24, **BOND), init(0, 1), init(ALPHA, .85), taper(ALPHA, (0, 0), (.2, 1), (.8, 1), (1, 0)), color(HEAL)],
                   [op('C_OP_FadeIn', m_flFadeInTimeMin=.3, m_flFadeInTimeMax=.3, m_bProportional=False), op('C_OP_MaintainSequentialPath', m_flNumToAssign=24.0, m_PathParams={**NOCOPY, **BOND})],
                   LIGHT_LINE, ('bond_plus',), most=24, before=MEASURE),
    'bond_plus': system(steady(5), [op('C_INIT_CreateAlongPath', m_fMaxDistance=1.5, m_PathParams={**NOCOPY, **BOND}), init(0, (1.8, 3.0)), init(LIFE, (.7, 1.1)), init(ALPHA, (.8, 1)), color(HEAL, LEAF), drift((-3, -3, 5), (3, 3, 12))],
                        [rise(0), op('C_OP_Decay'), *breathe(.2, .5)], [sprites('plus', add=True, bright=2)], most=8, before=MEASURE),

    'soul': system(once(), [op('C_INIT_CreateWithinSphereTransform'), offset((0, 0, 52)), init(0, 30), init(ALPHA, .85), color(GHOST)],
                   [op('C_OP_FadeIn', m_flFadeInTimeMin=.2, m_flFadeInTimeMax=.2, m_bProportional=False), pulse(ALPHA, .3, 1.6)], [sprites('wisp', add=True, bright=1.8)], ('soul_trail', 'soul_motes'), most=1, follow=True),
    'soul_trail': body('puff', 26, (12, 20), (.5, .9), (SOUL, GHOST), box=(0, 7), z=(30, 60), alpha=(.16, .34), spin=(-60, 60), ops=[grow(1, .3)], add=True, bright=1.2, most=26, fades=(.1, .7)),
    'soul_motes': body('dot', 30, (1, 2.4), (.4, .9), (SOUL, GHOST), box=(4, 18), z=(18, 72), up=(-16, 24), add=True, bright=3, most=30),

    'knife_smoke': system(once(40), [along(40), init(0, 1), init(LIFE, (1.5, 1.9)), init(ALPHA, (.5, .68)), taper(ALPHA, (0, 0), (.22, 1), (.93, 1), (1, 0)), taper(0, (0, .15), (.3, 1), (1, 1)), color((205, 209, 214), (228, 228, 226)), drift((-5, -5, -3), (5, 5, 9))],
                          [rise(0, drag=.04, gravity=4), op('C_OP_Decay'), op('C_OP_FadeOutSimple', m_flFadeOutTime=.75), op('C_OP_InterpolateRadius', m_flStartScale=1.0, m_flEndScale=3.4, m_flBias=.6)],
                          ribbon('trail', 170, 3), most=40, before=MEASURE),
    'rope': system(once(24), [along(24, **ROPE), init(0, .8), color((255, 255, 255))],
                   [op('C_OP_MaintainSequentialPath', m_flNumToAssign=24.0, m_PathParams={**NOCOPY, **ROPE})], cable('rope_cable', 1, span(220)), most=24, before=MEASURE),
}

VTEX = '''<!-- dmx encoding keyvalues2_noids 1 format vtex 1 -->
"CDmeVtex"
{
	"m_inputTextureArray" "element_array"
	[
		"CDmeInputTexture"
		{
			"m_name" "string" "0"
			"m_fileName" "string" "%s"
			"m_colorSpace" "string" "srgb"
			"m_typeString" "string" "2D"
			"m_imageProcessorArray" "element_array"
			[
			]
		}
	]
	"m_outputTypeString" "string" "2D"
	"m_outputFormat" "string" "BC7"
	"m_outputClearColor" "vector4" "0 0 0 0"
	"m_nOutputMinDimension" "int" "0"
	"m_nOutputMaxDimension" "int" "0"
	"m_textureOutputChannelArray" "element_array"
	[
		"CDmeTextureOutputChannel"
		{
			"m_inputTextureArray" "string_array" [ "0" ]
			"m_srcChannels" "string" "rgba"
			"m_dstChannels" "string" "rgba"
			"m_mipAlgorithm" "CDmeImageProcessor"
			{
				"m_algorithm" "string" "Box"
				"m_stringArg" "string" ""
				"m_vFloat4Arg" "vector4" "0 0 0 0"
			}
			"m_outputColorSpace" "string" "srgb"
		}
	]
	"m_vClamp" "vector3" "1 1 0"
	"m_bNoLod" "bool" "1"
}
'''


VMAT = """Layer0
{
	shader "%s.vfx"
%s
}
"""
COMPLEX = {'TextureNormal': 'materials/default/default_normal.tga', 'TextureAmbientOcclusion': '[1.000000 1.000000 1.000000 0.000000]'}


def flat(*rgb):
    rgb = rgb if len(rgb) == 3 else rgb * 3
    return '[%.6f %.6f %.6f 0.000000]' % rgb


def solid(paint, rough, normal=None, metal=0.0):
    out = {**COMPLEX, 'TextureColor': paint if isinstance(paint, str) else flat(*paint), 'TextureRoughness': flat(rough)}
    if normal:
        out['TextureNormal'] = normal
    if metal:
        out['g_flMetalness'] = metal
    return 'csgo_complex', out


VMATS = {
    'ice': ('csgo_complex', {**COMPLEX, 'F_SELF_ILLUM': 1, 'TextureColor': 'ice', 'TextureRoughness': '[0.120000 0.120000 0.120000 0.000000]',
                             'TextureSelfIllumMask': '[0.350000 0.350000 0.350000 0.000000]', 'g_flSelfIllumAlbedoFactor': 1.0, 'g_flSelfIllumScale': 1.0}),
    'gold': ('csgo_complex', {**COMPLEX, 'TextureColor': '[0.930000 0.620000 0.170000 0.000000]', 'TextureRoughness': '[0.280000 0.280000 0.280000 0.000000]', 'g_flMetalness': 1.0}),
    'ball': solid('ball', .55, 'ball_n'), 'barrel': solid('barrel', .52, 'barrel_n'), 'steel': solid('steel', .40, metal=1.0), 'rope': solid('rope', .95, 'rope_n'),
    'barrel_hot': ('csgo_complex', {**COMPLEX, 'F_SELF_ILLUM': 1, 'TextureColor': 'barrel', 'TextureNormal': 'barrel_n', 'TextureRoughness': flat(.52), 'g_vColorTint': '[1.000000 0.360000 0.220000 0.000000]',
                                    'TextureSelfIllumMask': flat(1), 'g_flSelfIllumAlbedoFactor': 1.0, 'g_flSelfIllumScale': 2.5}),
    'money': solid('bill', .85),
    'fur': solid('fur', .95), 'fur_pink': solid((.80, .38, .45), .9), 'band': solid((.045, .045, .05), .5), 'felt_purple': solid((.24, .035, .38), .85), 'felt_gold': solid((.80, .50, .04), .8),
    'suit_white': solid((.78, .79, .81), .38), 'suit_grey': solid((.10, .105, .115), .42, metal=.6), 'stripe': solid((.60, .045, .03), .45), 'visor': solid((.95, .58, .15), .09, metal=1.0),
    'strap': solid((.030, .030, .034), .85), 'lamp_orange': solid((.95, .45, .03), .55), 'lamp_lens': solid((.62, .64, .66), .12, metal=.8),
    'lamp_lit': ('csgo_complex', {**COMPLEX, 'F_SELF_ILLUM': 1, 'TextureColor': '[1.000000 0.970000 0.880000 0.000000]', 'TextureRoughness': flat(.3),
                                  'TextureSelfIllumMask': flat(1), 'g_flSelfIllumAlbedoFactor': 1.0, 'g_flSelfIllumScale': 6.0}),
    'rope_cable': ('cables', {'g_bFogEnabled': 1, 'TextureColor': 'rope', 'TextureNormal': 'rope_n', 'TextureRoughness': flat(.95), 'TextureMetalness': flat(0), 'TextureAmbientOcclusion': flat(1)}),
    'breach_wall': ('csgo_effects', {'F_ADDITIVE_BLEND': 1, 'F_RENDER_BACKFACES': 1, 'F_DO_NOT_CAST_SHADOWS': 1, 'g_bFogEnabled': 0, 'g_flColorBoost': 1.6, 'g_flOpacityScale': 1.0,
                                     'g_vColorTint': '[1.000000 0.480000 0.070000 0.000000]', 'TextureColor': '[1.000000 1.000000 1.000000 0.000000]', 'TextureTranslucency': 'wall',
                                     'g_vTexCoordScrollSpeed': '[0.250 0.000]'}),
    'shell': solid(f'materials/{PACK}/shell.jpg', .42, f'materials/{PACK}/shell_n.jpg'),
    'headcrab': solid(f'materials/{PACK}/headcrab.jpg', .42, f'materials/{PACK}/headcrab_n.jpg'),
    'timber': solid(f'materials/{PACK}/timber.jpg', .82, f'materials/{PACK}/timber_n.jpg'),
}


def ballshape(r, surface):
    return {'_class': 'PhysicsShapeSphere', 'parent_bone': '', 'surface_prop': surface, 'collision_prop': 'default', 'radius': r, 'center': [0.0, 0.0, 0.0]}


def hull(name, surface):
    return {'_class': 'PhysicsHullFile', 'filename': f'models/{PACK}/{name}.fbx', 'parent_bone': '', 'surface_prop': surface, 'collision_prop': 'default', 'import_scale': 1.0}


def box(size, origin, angles=(0, 0, 0), surface='Wood_Plank'):
    return {'_class': 'PhysicsShapeBox', 'parent_bone': '', 'surface_prop': surface, 'collision_prop': 'default', 'origin': [float(x) for x in origin],
            'angles': [float(x) for x in angles], 'dimensions': [float(x) for x in size]}


LOOSE = {'_class': 'GameDataList', 'children': [{'_class': 'GenericGameData', 'name': '', 'game_class': 'prop_data', 'game_keys': {
    'base': 'Cardboard.Small', 'allowstatic': False, 'dmg.bullets': -1.0, 'dmg.club': -1.0, 'dmg.explosive': -1.0, 'dmg.fire': -1.0, 'health': -1.0}}]}
SKINS = {'barrel': {'barrel': 'barrel_hot'}}

for t in DECALS:
    VMATS['decal_' + t] = ('csgo_projected_decals', {**COMPLEX, 'F_CUTOFF_ANGLE': 1, 'g_flCutoffAngle': 62.0, 'g_flCutoffAngleSoftness': .4, 'TextureColor': 'scorch' if t == 'scorch' else '[1.000000 1.000000 1.000000 0.000000]',
                                                     'TextureTranslucency': t + '_mask', 'TextureRoughness': '[0.900000 0.900000 0.900000 0.000000]', 'g_bFogEnabled': 1})

VMDLS = {
    'ice_crystals': (['ice'], []),
    'holy_grenade': (['gold'], [ballshape(2.6, 'metal')]),
    'barricade': (['timber'], [box((126, 13, 78), (0, 1, 39)), box((98, 14, 3.4), (0, 14.5, 37.3))]),
    'breach_wall': (['breach_wall'], []),
    'turtle_shell': (['shell'], []),
    'baseball': (['ball'], [ballshape(2.3, 'rubber')]),
    'grapple_hook': (['steel', 'rope'], []),
    'money': (['money'], [box((15.4, 7, 5), (0, 0, 2.5), surface='paper'), LOOSE]),
    'camera': (['suit_white', 'suit_grey', 'steel', 'lamp_lens', 'stripe'], [box((14, 4.4, 5), (-1, 0, 0), surface='metal')]),
    'barrel': (['barrel', 'steel'], [hull('barrel', 'metal_barrel')]),
    'bunny_ears': (['fur', 'fur_pink', 'band'], []),
    'jester_hat': (['felt_purple', 'felt_gold', 'gold'], []),
    'astronaut_helmet': (['suit_white', 'visor', 'suit_grey', 'stripe'], []),
    'astronaut_helmet_mask': (['suit_white', 'visor', 'suit_grey', 'stripe'], []),
    'headcrab': (['headcrab'], []),
    'jetpack': (['suit_white', 'stripe', 'suit_grey', 'steel'], []),
    'headlamp': (['strap', 'lamp_orange', 'suit_grey', 'steel', 'lamp_lens'], []),
    'headlamp_lit': (['strap', 'lamp_orange', 'suit_grey', 'steel', 'lamp_lens'], []),
}
MODEL_HEADER = '<!-- kv3 encoding:text:version{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d} format:modeldoc41:version{12fc9d44-453a-4ae4-b4d9-7e2ac0bbd4e0} -->\n'


def vmat(shader, values):
    rows = []
    for k, v in values.items():
        if k.startswith('Texture') and '/' not in v and v[0] != '[':
            v = f'materials/{PACK}/fx_{v}.png'
        rows.append(f'\t{k} "{v}"')
    return VMAT % (shader, '\n'.join(rows))


def vmdl(name, materials, shapes):
    lit = name.endswith('_lit')
    remaps = [{'from': f'{m}.vmat', 'to': f'materials/{PACK}/{"lamp_lit" if lit and m == "lamp_lens" else m}.vmat'} for m in materials]
    nodes = [{'_class': 'RenderMeshList', 'children': [{'_class': 'RenderMeshFile', 'filename': f'models/{PACK}/{name.removesuffix("_lit")}.fbx', 'import_scale': 1.0}]},
             {'_class': 'MaterialGroupList', 'children': [{'_class': 'DefaultMaterialGroup', 'remaps': remaps, 'use_global_default': False, 'global_default_material': ''}]}]
    if name in SKINS:
        nodes[1]['children'].append({'_class': 'MaterialGroup', 'name': 'hot', 'remaps': [{'from': r['to'], 'to': r['to'].replace(f'/{a}.', f'/{b}.')} for r in remaps for a, b in SKINS[name].items() if f'/{a}.' in r['to']]})
    solids = [s for s in shapes if s['_class'].startswith('Physics')]
    if solids:
        nodes.append({'_class': 'PhysicsShapeList', 'children': solids})
    nodes += [s for s in shapes if s not in solids]
    return MODEL_HEADER + kv({'rootNode': {'_class': 'RootNode', 'children': nodes, 'model_archetype': '', 'primary_associated_entity': ''}}).lstrip('\n') + '\n'


def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(text)


def main():
    materials = os.path.join(CONTENT, 'materials', PACK)
    if '--textures' in sys.argv:
        import fx_textures
        os.makedirs(materials, exist_ok=True)
        for f in os.listdir(materials):
            if f.startswith('fx_'):
                os.remove(os.path.join(materials, f))
        used = {v for _, values in VMATS.values() for v in values.values()}
        for name in fx_textures.TEXTURES:
            image = fx_textures.draw(name)
            if name in SPRITES or name in used:
                image.save(os.path.join(materials, f'fx_{name}.png'), optimize=True)
            if name in DECALS:
                image.getchannel('A').point(lambda a: round((a / 255) ** .6 * 255)).save(os.path.join(materials, f'fx_{name}_mask.png'), optimize=True)
            if name in SPRITES:
                write(os.path.join(materials, f'fx_{name}.vtex'), (VTEX % f'materials/{PACK}/fx_{name}.png').replace('"1 1 0"', '"1 0 0"' if name == 'trail' else '"1 1 0"'))
    for name, (shader, values) in VMATS.items():
        write(os.path.join(materials, name + '.vmat'), vmat(shader, values))
    for name, (used, shapes) in VMDLS.items():
        write(os.path.join(CONTENT, 'models', PACK, name + '.vmdl'), vmdl(name, used, shapes))
    for name, body in SYSTEMS.items():
        write(os.path.join(CONTENT, 'particles', PACK, name + '.vpcf'), HEADER + kv(body).lstrip('\n') + '\n')
    print(len(SYSTEMS), 'particles,', len(VMDLS), 'models')


if __name__ == '__main__':
    main()
