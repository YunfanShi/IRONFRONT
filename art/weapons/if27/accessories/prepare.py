"""Flatten the five approved static GLBs for Unity. Run with numpy and a staging directory argument."""
import hashlib
import json
from pathlib import Path
import struct
import sys

import numpy as np

workspace = Path(__file__).resolve().parents[5]
stage = Path(sys.argv[1])
stage.mkdir(parents=True, exist_ok=True)
sources = {"Prism": "IF27-Prism2-v4/Prism02-v4.glb", "L1": "IF27-Accessories/轻型握把/light.glb",
           "S2": "IF27-Accessories/稳定握把/stable.glb", "Q25": "IF27-Accessories/快换弹匣/quick.glb",
           "M40": "IF27-Accessories/扩容弹匣/extended.glb"}
for key, relative in sources.items():
    raw = (workspace / "output" / relative).read_bytes()
    size = struct.unpack_from("<I",raw,12)[0]
    doc = json.loads(raw[20:20+size])
    blob = raw[28+size:]
    def accessor(index):
        a = doc["accessors"][index]; v = doc["bufferViews"][a["bufferView"]]
        dtype = np.dtype({5126:"<f4",5125:"<u4",5123:"<u2",5121:"u1"}[a["componentType"]])
        width = {"SCALAR":1,"VEC3":3,"VEC2":2}[a["type"]]
        return np.ndarray((a["count"],width),dtype,blob,v.get("byteOffset",0)+a.get("byteOffset",0),
                          (v.get("byteStride",dtype.itemsize*width),dtype.itemsize))
    def tex(binding):
        if not binding:return ""
        im = doc["images"][doc["textures"][binding["index"]]["source"]]
        view = doc["bufferViews"][im["bufferView"]]; pos=view.get("byteOffset",0)
        data=blob[pos:pos+view["byteLength"]]
        name="map_"+hashlib.sha256(data).hexdigest()[:12]+".png"
        (stage/name).write_bytes(data)
        return name
    materials=[]
    for m in doc["materials"]:
        p=m.get("pbrMetallicRoughness",{})
        materials.append(dict(name=m["name"],color=p.get("baseColorFactor",[1]*4),
            metallic=p.get("metallicFactor",1),roughness=p.get("roughnessFactor",1),
            normal=tex(m.get("normalTexture")),baseMap=tex(p.get("baseColorTexture")),
            bump=m.get("normalTexture",{}).get("scale",1),orm=tex(p.get("metallicRoughnessTexture"))))
    vertices=[]; groups=[[] for m in materials]; count=0
    def visit(index,parent):
        global count
        node=doc["nodes"][index]
        if "matrix" in node: local=np.array(node["matrix"]).reshape(4,4).T
        else:
            x,y,z,w=node.get("rotation",[0,0,0,1]);local=np.eye(4)
            local[:3,:3]=np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],
                [2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],
                [2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]])@np.diag(node.get("scale",[1]*3))
            local[:3,3]=node.get("translation",[0]*3)
        world=parent@local
        if "mesh" in node:
            for p in doc["meshes"][node["mesh"]]["primitives"]:
                attr=p["attributes"];pos=accessor(attr["POSITION"])@world[:3,:3].T+world[:3,3]
                nor=accessor(attr["NORMAL"])@np.linalg.inv(world[:3,:3])
                nor/=np.maximum(np.linalg.norm(nor,axis=1,keepdims=True),1.e-9)
                uv=accessor(attr["TEXCOORD_0"]).copy() if "TEXCOORD_0" in attr else np.zeros((len(pos),2))
                uv[:,1]=1-uv[:,1]
                vertices.append(np.column_stack((pos[:,[2,1,0]],nor[:,[2,1,0]],uv)))
                tri=accessor(p["indices"]).reshape(-1,3).astype(np.int32)+count
                groups[p["material"]].append(tri[:,::-1] if np.linalg.det(world[:3,:3])>0 else tri)
                count+=len(pos)
        for c in node.get("children",[]):visit(c,world)
    for root in doc["scenes"][doc.get("scene",0)]["nodes"]:visit(root,np.eye(4))
    verts=np.concatenate(vertices)
    low=verts[:,:3].min(axis=0);high=verts[:,:3].max(axis=0)
    top=verts[verts[:,1]>high[1]-.06,:3]
    origin=(top.min(axis=0)+top.max(axis=0))*.5;origin[1]=high[1]
    if key=="Prism":origin=(low+high)*.5;origin[1]=low[1]
    verts[:,:3]-=origin
    with (stage/(key+".bin")).open("wb") as f:
        f.write(struct.pack("<i",count));f.write(verts.astype("<f4").tobytes())
        f.write(struct.pack("<i",len(groups)))
        for group in groups:
            indices=np.concatenate(group).astype("<i4");f.write(struct.pack("<i",indices.size));f.write(indices.tobytes())
    (stage/(key+".json")).write_text(json.dumps({"materials":materials}))
    print(key,count,high-low)
