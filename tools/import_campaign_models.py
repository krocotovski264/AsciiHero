"""Pack the approved Meshy GLBs for the ASCII renderer (numpy and Pillow required)."""
import argparse
import gzip
import io
import json
from pathlib import Path
import struct
import uuid
import zipfile

import numpy as np
from PIL import Image

BIRDS = {"goose", "hen"}
QUADRUPEDS = {"dog", "cat", "hare", "rideable-pig", "riding-horse"}

def transform(node):
    if "matrix" in node:
        return np.array(node["matrix"]).reshape(4,4,order="F")
    x,y,z,w = node.get("rotation", [0,0,0,1])
    matrix = np.identity(4)
    matrix[:3,:3] = np.array([
        [1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)],
        [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)],
        [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]]) @ np.diag(node.get("scale", [1,1,1]))
    matrix[:3,3] = node.get("translation", [0,0,0])
    return matrix

def read_glb(raw):
    magic, version, file_size, size, kind = struct.unpack_from("<4sIIII",raw)
    assert (magic, version, file_size, kind) == (b"glTF",2,len(raw),0x4E4F534A)
    doc = json.loads(raw[20:20+size])
    data = memoryview(raw)[28+size:]
    meshes = []
    def walk(i,parent):
        node = doc["nodes"][i]
        matrix = parent @ transform(node)
        if "mesh" in node:
            meshes.append((doc["meshes"][node["mesh"]], matrix))
        for child in node.get("children",[]):
            walk(child,matrix)
    for i in doc["scenes"][doc.get("scene",0)]["nodes"]:
        walk(i,np.identity(4))
    [(mesh,matrix)] = meshes
    [primitive] = mesh["primitives"]
    assert primitive.get("mode",4) == 4
    def extract(i):
        a = doc["accessors"][i]; v = doc["bufferViews"][a["bufferView"]]
        dtype = np.dtype({5121:"u1",5123:"<u2",5125:"<u4",5126:"<f4"}[a["componentType"]])
        col = {"SCALAR":1,"VEC2":2,"VEC3":3}[a["type"]]
        return np.ndarray((a["count"],col),dtype=dtype,buffer=data,
            offset=v.get("byteOffset",0)+a.get("byteOffset",0),strides=(v.get("byteStride",col*dtype.itemsize),dtype.itemsize))
    attrs = primitive["attributes"]
    vertices = extract(attrs["POSITION"]) @ matrix[:3,:3].T + matrix[:3,3]
    normals = extract(attrs["NORMAL"]) @ np.linalg.inv(matrix[:3,:3])
    normals /= np.maximum(1e-6,np.linalg.norm(normals,axis=1,keepdims=True))
    vertices[:,0] *= -1; normals[:,0] *= -1
    vertices[:,1] -= vertices[:,1].min()
    uv = extract(attrs["TEXCOORD_0"]).copy(); uv[:,1] = 1 - uv[:,1]
    triangles = extract(primitive["indices"]).reshape(-1,3)[:,[0,2,1]]
    texture_index = doc["materials"][primitive["material"]]["pbrMetallicRoughness"]["baseColorTexture"]["index"]
    image = doc["images"][doc["textures"][texture_index]["source"]]
    image_view = doc["bufferViews"][image["bufferView"]]
    start = image_view.get("byteOffset",0)
    return vertices,normals,uv,triangles,bytes(data[start:start+image_view["byteLength"]])

def pack(name,raw):
    vertices,normals,uv,triangles,tex = read_glb(raw)
    if name == "cat":
        # The approved cat is diagonally posed; align its long axis with +Z.
        horizontal = vertices[:, [0,2]]
        _, axes = np.linalg.eigh(np.cov(horizontal.T))
        head = horizontal[vertices[:,1] > .76*vertices[:,1].max()].mean(axis=0)
        forward = axes[:,1]
        if np.dot(forward, head) < 0:
            forward = -forward
        turn = np.column_stack(([forward[1],-forward[0]],forward))
        vertices[:,[0,2]] = horizontal @ turn
        normals[:,[0,2]] = normals[:,[0,2]] @ turn
        vertices[:,[0,2]] -= (vertices[:,[0,2]].max(axis=0)+vertices[:,[0,2]].min(axis=0))*.5
    assert 0 < len(vertices) < 65536 and triangles.max() < len(vertices)
    assert np.isfinite(vertices).all() and np.isfinite(normals).all() and np.isfinite(uv).all()
    assert np.abs(vertices).max() < 4 and np.abs(uv).max() < 4
    with Image.open(io.BytesIO(tex)) as src:
        resolution = 256 if name in BIRDS | QUADRUPEDS else 512
        src.thumbnail((resolution,resolution),Image.Resampling.LANCZOS)
        encoded = io.BytesIO()
        src.convert("RGB").save(encoded,format="JPEG",quality=87,optimize=True)
    pixels = encoded.getvalue()
    content = io.BytesIO()
    content.write(struct.pack("<4sHII",b"AHM1",len(vertices),triangles.size,len(pixels)))
    content.write(pixels)
    content.write(np.rint(vertices*8000).astype("<i2").tobytes())
    content.write(np.rint(normals*127).astype("i1").tobytes())
    content.write(np.rint(uv*8192).astype("<i2").tobytes())
    content.write(triangles.astype("<u2").tobytes())
    return gzip.compress(content.getvalue(),compresslevel=9,mtime=0)

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive",type=Path)
    parser.add_argument("--out",type=Path,default=Path("Unity/Assets/Resources/CampaignModels"))
    args = parser.parse_args()
    args.out.mkdir(parents=True,exist_ok=True)
    with zipfile.ZipFile(args.archive) as source:
        for path in source.namelist():
            if not path.endswith(".glb"):
                continue
            name = Path(path).stem
            target = args.out / (name+".bytes")
            target.write_bytes(pack(name,source.read(path)))
            guid = uuid.uuid5(uuid.NAMESPACE_URL,"asciihero/campaign-models/"+name).hex
            target.with_suffix(".bytes.meta").write_text(f"fileFormatVersion: 2\nguid: {guid}\nTextScriptImporter:\n  externalObjects: {{}}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n")
if __name__ == "__main__":
    main()
