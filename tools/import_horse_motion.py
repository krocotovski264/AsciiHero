"""Pack the skinned Meshy horse and its animation clips for AsciiHero."""
import argparse
import gzip
import io
import json
from pathlib import Path
import struct

import numpy as np
from PIL import Image
from scipy.spatial.transform import Rotation, Slerp

from import_campaign_models import transform

BASIS = np.diag([-1, 1, 1])
FPS = 30
CLIPS = ("idle", "idle-alt", "walk", "canter", "sprint", "turn-left", "turn-right")


class Model:
    def __init__(self, path):
        raw = Path(path).read_bytes()
        magic, version, length, size, kind = struct.unpack_from("<4sIIII", raw)
        assert (magic, version, length, kind) == (b"glTF", 2, len(raw), 0x4E4F534A)
        self.doc = json.loads(raw[20:20 + size])
        self.buf = memoryview(raw)[28 + size:]
        self.nodes = self.doc["nodes"]
        self.by_name = {b.get("name"): i for i, b in enumerate(self.nodes)}
        self.parents = {child: i for i, node in enumerate(self.nodes) for child in node.get("children", ())}

    def array(self, idx):
        a = self.doc["accessors"][idx]
        v = self.doc["bufferViews"][a["bufferView"]]
        dt = np.dtype({5121: "u1", 5123: "<u2", 5125: "<u4", 5126: "<f4"}[a["componentType"]])
        width = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[a["type"]]
        return np.ndarray((a["count"], width), dtype=dt, buffer=self.buf,
                          offset=v.get("byteOffset", 0) + a.get("byteOffset", 0),
                          strides=(v.get("byteStride", width * dt.itemsize), dt.itemsize))

    def texture(self, primitive):
        mat = self.doc["materials"][primitive["material"]]["pbrMetallicRoughness"]
        texture = self.doc["textures"][mat["baseColorTexture"]["index"]]
        view = self.doc["bufferViews"][self.doc["images"][texture["source"]]["bufferView"]]
        offset = view.get("byteOffset", 0)
        with Image.open(io.BytesIO(self.buf[offset:offset + view["byteLength"]])) as image:
            image.thumbnail((512, 512), Image.Resampling.LANCZOS)
            output = io.BytesIO()
            image.convert("RGB").save(output, "JPEG", quality=88, optimize=True)
        return output.getvalue()


def quant(values, factor):
    rounded = np.rint(values * factor)
    assert np.isfinite(rounded).all() and np.abs(rounded).max() <= 32767
    return rounded.astype("<i2").tobytes()


def native_rotation(rotation):
    return Rotation.from_matrix(BASIS @ rotation.as_matrix() @ BASIS).as_quat()


def pack(rig, motion, intervals, height):
    rigged = next(b for b in rig.nodes if "skin" in b and "mesh" in b)
    skin = rig.doc["skins"][rigged["skin"]]
    [primitive] = rig.doc["meshes"][rigged["mesh"]]["primitives"]
    attrs = primitive["attributes"]
    mesh_transform = transform(rigged)
    # Meshy exports the skinned mesh at the rig origin.
    assert np.allclose(mesh_transform, np.eye(4), atol=.0001)
    pos = rig.array(attrs["POSITION"]) @ BASIS
    scale = height / np.ptp(pos[:, 1])
    offset = np.array([0, -pos[:, 1].min() * scale, 0])
    nrm = rig.array(attrs["NORMAL"]) @ BASIS
    pos = pos * scale + offset
    uv = rig.array(attrs["TEXCOORD_0"]).copy()
    uv[:, 1] = 1 - uv[:, 1]
    faces = rig.array(primitive["indices"]).reshape(-1, 3)[:, [0, 2, 1]]
    assert 0 < len(pos) < 65536 and faces.max() < len(pos)
    texture = rig.texture(primitive)
    joints = skin["joints"]
    assert len(joints) < 255
    joint_number = {idx: i for i, idx in enumerate(joints)}
    skin_ids = rig.array(attrs["JOINTS_0"])
    weights = rig.array(attrs["WEIGHTS_0"])
    assert skin_ids.max() < len(joints) and np.allclose(weights.sum(1), 1, atol=.016)
    data = io.BytesIO()
    data.write(struct.pack("<4sHIIB", b"RH01", len(pos), faces.size, len(texture), len(joints)))
    data.write(texture)
    data.write(quant(pos, 8000))
    data.write(np.rint(nrm * 127).astype("i1").tobytes())
    data.write(quant(uv, 8192))
    data.write(faces.astype("<u2").tobytes())
    data.write(skin_ids.astype("u1").tobytes())
    data.write(np.rint(weights * 255).astype("u1").tobytes())

    def pose(position, rotation, parent):
        translation = (position @ BASIS) * scale
        if parent == 255:
            translation += offset
        return quant(translation, 8000), quant(native_rotation(rotation), 32767)

    parents = []
    rest = []
    names = [rig.nodes[j]["name"] for j in joints]
    for j in joints:
        node = rig.nodes[j]
        parent = joint_number.get(rig.parents.get(j), 255)
        matrix = transform(node)
        assert np.allclose(np.linalg.norm(matrix[:3, :3], axis=0), 1, atol=.0005)
        local = matrix[:3, 3], Rotation.from_matrix(matrix[:3, :3])
        data.write(bytes([parent]))
        for field in pose(*local, parent):
            data.write(field)
        parents.append(parent)
        rest.append(local)

    root = parents.index(255)
    assert parents.count(255) == 1

    def world_poses(local):
        world = {}
        def joint(i):
            if i not in world:
                position, rotation = local[i]
                matrix = np.broadcast_to(np.eye(4), (len(position),4,4)).copy()
                matrix[:,:3,:3] = BASIS @ rotation.as_matrix() @ BASIS
                matrix[:,:3,3] = (position @ BASIS) * scale
                if i == root:
                    matrix[:,:3,3] += offset
                else:
                    matrix = joint(parents[i]) @ matrix
                world[i] = matrix
            return world[i]
        return np.array([joint(i) for i in range(len(joints))])

    bind = np.linalg.inv(world_poses([(p[None,:],r) for p,r in rest])[:,0])
    hoof = pos[:,1] < .23
    hoof_ids = skin_ids[hoof]
    hoof_weights = weights[hoof]
    hoof_points = np.column_stack((pos[hoof],np.ones(hoof.sum())))
    data.write(bytes([names.index("spine2"), names.index("neck_02"), len(intervals)]))
    for clip_index, start, end in intervals:
        animation = motion.doc["animations"][clip_index]
        length = end - start
        frames = max(2, round(length * FPS))
        times = np.linspace(start, end, frames, endpoint=False)
        channel_map = {}
        for channel in animation["channels"]:
            sampler = animation["samplers"][channel["sampler"]]
            path = channel["target"]["path"]
            name = motion.nodes[channel["target"]["node"]].get("name")
            if name not in names or path not in ("rotation", "translation"):
                continue
            interpolation = sampler.get("interpolation", "LINEAR")
            assert interpolation in ("STEP", "LINEAR")
            time = motion.array(sampler["input"]).ravel()
            value = motion.array(sampler["output"])
            if interpolation == "STEP":
                sampled = value[np.clip(np.searchsorted(time,times,side="right")-1,0,len(time)-1)]
            elif path == "rotation":
                sampled = (Slerp(time, Rotation.from_quat(value))(np.clip(times, time[0], time[-1])).as_quat()
                           if len(time) > 1 else np.repeat(value, frames, axis=0))
            else:
                sampled = np.array([np.interp(times, time, comp) for comp in value.T]).T
            channel_map[name, path] = sampled
        assert len(channel_map) >= len(names) // 2
        data.write(struct.pack("<Hf", frames, length))
        local = []
        for j, name in enumerate(names):
            p0, r0 = rest[j]
            positions = channel_map.get((name, "translation"), np.broadcast_to(p0, (frames, 3)))
            rotations = channel_map.get((name, "rotation"), np.broadcast_to(r0.as_quat(), (frames, 4)))
            rotations = Rotation.from_quat(rotations)
            if parents[j] == 255:
                basis = transform(rig.nodes[joints[j]]) @ np.linalg.inv(transform(motion.nodes[motion.by_name[name]]))
                positions = positions @ basis[:3,:3].T + basis[:3,3]
                # Path travel and heading belong to Unity. Preserve the small lateral
                # sway on idle/walk, but strip authored planar motion on sprint/turns.
                if clip_index >= 4:
                    positions[:,[0,2]] = p0[[0,2]]
                rotations = Rotation.from_matrix(basis[:3,:3]) * rotations
                forward = rotations.apply([0,0,1])
                yaw = np.arctan2(forward[:,0],forward[:,2])
                rotations = Rotation.from_rotvec(np.column_stack((0*yaw,-yaw,0*yaw))) * rotations
            local.append((positions,rotations))
        matrices = np.einsum("jfab,jbc->jfac",world_poses(local),bind)
        ground_shift = np.empty(frames)
        for f in range(frames):
            y = np.einsum("nkj,nj->nk",matrices[:,f][hoof_ids,1],hoof_points)
            ground_shift[f] = max(0,.006-(y*hoof_weights).sum(1).min())
        root_positions = local[root][0].copy()
        root_positions[:,1] += ground_shift/scale
        local[root] = root_positions,local[root][1]
        for (positions,rotations),parent in zip(local,parents):
            for field in pose(positions,rotations,parent):
                data.write(field)
    return gzip.compress(data.getvalue(), compresslevel=9, mtime=0)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rig")
    parser.add_argument("animation")
    parser.add_argument("out", type=Path)
    parser.add_argument("--height", type=float, default=1.8)
    parser.add_argument("--intervals", help="seven JSON tuples [animation index, start seconds, exclusive end seconds]")
    args = parser.parse_args()
    mesh, motion = Model(args.rig), Model(args.animation)
    clips = motion.doc["animations"]
    intervals = json.loads(args.intervals) if args.intervals else [
        (i, 0, float(max(motion.array(s["input"])[-1, 0] for s in clip["samplers"])))
        for i, clip in enumerate(clips)
    ]
    assert len(intervals) == len(CLIPS), [(c.get("name"), len(c["channels"])) for c in clips]
    args.out.write_bytes(pack(mesh, motion, intervals, args.height))
