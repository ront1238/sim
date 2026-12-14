# Run with Blender -b --factory-startup --python-exit-code 1 -P Tools/check_runner_skin.py
import bpy
from pathlib import Path
folder = Path(__file__).resolve().parents[1] / 'Assets/project/Characters/Custom/Runner'
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(folder/'Character.fbx'))
rig, = [o for o in bpy.context.scene.objects if o.type == 'ARMATURE']
assert [b.name for b in rig.data.bones if not b.parent] == ['Hips']
meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
assert meshes
for o in meshes:
    assert o.find_armature() == rig, o.name
    for v in o.data.vertices:
        assert any(g.weight > 0 and o.vertex_groups[g.group].name in rig.data.bones for g in v.groups), (o.name,v.index)
for i in range(7):
    name = f'RaceColor{i}'
    assert (folder/'Textures'/(name+'.png')).is_file()
    assert any(n.type == 'TEX_IMAGE' and n.image and n.image.name == name for n in bpy.data.materials[name].node_tree.nodes)
print('PASS',len(meshes),'meshes',sum(len(o.data.vertices) for o in meshes),'vertices')
# Contract of the bundled sample only, not a restriction on imported FBX files.
for i in range(7):
    name = f'RaceColor{i}'
    image = bpy.data.images[name]
    assert tuple(image.size) == (8, 8)
    assert len(set(zip(*[iter(image.pixels[:])] * 4))) == 1
    assert any(link.from_node.type == 'TEX_IMAGE' and link.from_node.image == image
               and link.to_socket.name == 'Base Color'
               for link in bpy.data.materials[name].node_tree.links)
assert any(g.name == 'LeftUpperLeg' for obj in meshes for g in obj.vertex_groups)
print('PASS: seven uniform Base Color swatches, left leg weighted group present')
