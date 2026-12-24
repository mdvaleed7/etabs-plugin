"""Deterministic synthetic ETABS tall/podium QA fixture, model plan only. No CSI calls."""
import json, math, pathlib, sys
OUT=pathlib.Path(__file__).resolve().parent/"TALL_PODIUM_QA_PLAN.json"
points={}
frames=[]
areas=[]
loads=[]
stories=[]
def point(x,y,k):
    id=f"J_{k:02d}_{x+12:02d}_{y+12:02d}"
    xyz=[x,y,round(k*3.2,10)]
    if id in points: assert points[id]["xyz_m"]==xyz
    else: points[id]={"id":id,"xyz_m":xyz,"fixed_base":k==0}
    return id
def frame(name,kind,section,a,b):
    assert a!=b
    frames.append({"id":name,"kind":kind,"section":section,"points":[a,b]})
def area(name,role,section,ids):
    assert len(set(ids))==4
    areas.append({"id":name,"role":role,"section":section,"points":ids})
def wall_line(k,a,b,role,section,index):
    area(f"W_{k:02d}_{role}_{index:03d}",role,section,[point(*a,k-1),point(*b,k-1),point(*b,k),point(*a,k)])
def edge_ring(r):
    s=list(range(-r,r+1,4))
    return [((a,-r),(b,-r)) for a,b in zip(s,s[1:])]+[((r,a),(r,b)) for a,b in zip(s,s[1:])]+[((b,r),(a,r)) for a,b in zip(s,s[1:])]+[((-r,b),(-r,a)) for a,b in zip(s,s[1:])]
for k in range(1,21):
    podium=k<=2
    r=12 if podium else 8
    g=list(range(-r,r+1,4))
    story=f"QA_L{k:02d}"
    stories.append({"name":story,"z_m":round(k*3.2,10),"height_m":3.2,"podium":podium,"diaphragm_model":"semirigid shell"})
    core=edge_ring(4)
    perim=edge_ring(12) if podium else []
    no_beam={frozenset([a,b]) for a,b in core+perim}
    for x in g:
        for y in g:
            frame(f"C_{k:02d}_{x+12:02d}_{y+12:02d}","Column","QA_COL",point(x,y,k-1),point(x,y,k))
    for x0,x1 in zip(g,g[1:]):
        for y in g:
            if frozenset([(x0,y),(x1,y)]) not in no_beam:
                frame(f"BX_{k:02d}_{x0+12:02d}_{y+12:02d}","Beam","QA_BEAM",point(x0,y,k),point(x1,y,k))
    for y0,y1 in zip(g,g[1:]):
        for x in g:
            if frozenset([(x,y0),(x,y1)]) not in no_beam:
                frame(f"BY_{k:02d}_{x+12:02d}_{y0+12:02d}","Beam","QA_BEAM",point(x,y0,k),point(x,y1,k))
    for x0,x1 in zip(g,g[1:]):
        for y0,y1 in zip(g,g[1:]):
            area(f"S_{k:02d}_{x0+12:02d}_{y0+12:02d}","BackstayDiaphragm" if podium else "TowerSlab","QA_PODIUM" if podium else "QA_SLAB",
                 [point(x0,y0,k),point(x1,y0,k),point(x1,y1,k),point(x0,y1,k)])
    for i,(a,b) in enumerate(core):wall_line(k,a,b,"TowerCore","QA_WALL_CORE",i)
    for i,(a,b) in enumerate(perim):wall_line(k,a,b,"BackstayPerimeterWall","QA_WALL_PODIUM",i)
    for x,y in ((-r,-r),(r,-r),(r,r),(-r,r)):
        node=point(x,y,k)
        for name,xyz in [("QA_MASS",(0,0,-500 if podium else -250)),("QA_EQX",(25,0,0)),("QA_EQY",(0,20,0)),
                         ("QA_WX",(5,0,0)),("QA_WY",(0,4,0))]:
            loads.append({"pattern":name,"point":node,"force_kN":xyz})
def net(name):
    f=[0,0,0];m=[0,0,0]
    for l in loads:
        if l["pattern"]!=name:continue
        x,y,z=points[l["point"]]["xyz_m"];fx,fy,fz=l["force_kN"]
        f=[f[0]+fx,f[1]+fy,f[2]+fz]
        m=[m[0]+y*fz-z*fy,m[1]+z*fx-x*fz,m[2]+x*fy-y*fx]
    return {"applied_F_kN":f,"applied_M_about_origin_kNm":m,"support_reaction_F_kN":[-v for v in f],"support_reaction_M_about_origin_kNm":[-v for v in m]}
assert len({o["id"] for o in frames+areas})==len(frames)+len(areas)
assert all(i in points for o in frames+areas for i in o["points"])
assert len(stories)==20 and stories[-1]["z_m"]==64
assert len([o for o in areas if o["role"]=="BackstayDiaphragm"])==72
assert len([o for o in areas if o["role"]=="BackstayPerimeterWall"])==48
assert all(o["fixed_base"]==(o["xyz_m"][2]==0) for o in points.values())
expected={name:net(name) for name in ["QA_MASS","QA_EQX","QA_EQY","QA_WX","QA_WY"]}
assert expected["QA_MASS"]["support_reaction_F_kN"]==[0,0,22000]
assert expected["QA_EQX"]["applied_F_kN"]==[2000,0,0]
assert math.isclose(expected["QA_EQX"]["applied_M_about_origin_kNm"][1],67200)
assert expected["QA_EQY"]["applied_F_kN"]==[0,1600,0]
assert math.isclose(expected["QA_EQY"]["applied_M_about_origin_kNm"][0],-53760)
manifest={"tag":"NOT_FOR_CONSTRUCTION_DISPOSABLE_TALL_PODIUM_QA","native_generation":"NOT_CHECKED – geometry and forces are an offline plan only.",
          "units":"kN_m_C","height_m":64,"stories":stories,"points":sorted(points.values(),key=lambda p:p["id"]),"frames":frames,"areas":areas,
          "sections":{"QA_COL":{"kind":"ConcreteRectangle","b_m":.6,"h_m":.6},"QA_BEAM":{"kind":"ConcreteRectangle","b_m":.4,"h_m":.6},
              "QA_PODIUM":{"kind":"ThinShellSlab","t_m":.3},"QA_SLAB":{"kind":"ThinShellSlab","t_m":.2},"QA_WALL_CORE":{"kind":"ThinShellWall","t_m":.3},"QA_WALL_PODIUM":{"kind":"ThinShellWall","t_m":.3}},
          "material":{"name":"QA_SYNTHETIC_ELASTIC_CONCRETE","E_kPa":25000000,"nu":.2,"unit_weight_kN_m3":25,"note":"Numerical material only; no strength/ductile design qualification."},
          "mass_source":{"include_elements":False,"include_added_mass":False,"include_loads":True,"terms":[{"pattern":"QA_MASS","factor":1}],
                         "pattern_self_weight_multipliers":{name:0 for name in expected},"expected_seismic_weight_kN":22000,
                         "expected_tonnes_if_g_9_80665":22000/9.80665,
                         "note":"Load-only mass, no self-weight or duplicate added mass. Verify ETABS actual mass conversion and constraints; model not design."},
          "loads":loads,"expected_single_case_equilibrium":expected,
          "bound_scope":{"podium":{"target_roles":["BackstayDiaphragm","BackstayPerimeterWall"],"note":"No auto-apply factors. Reviewed native factors and exact assignment proof required; leave tower core/non-target members unchanged."},
                         "foundation":{"target_roles":[],"note":"Independent fixture required for foundation springs. Fixed base is baseline, not geotechnical model."}},
          "modal":{"desired_min":12,"desired_max":60,"status":"NOT_CHECKED; mode quantities/participation require actual solved model and independent comparison; no invented eigenvalues.",
                   "spectrum":"Define synthetic user function from an approved source only on disposable model; validate function/units before assigning. No current project/code-spectrum premise."}}
if OUT.exists():
    old=json.loads(OUT.read_text(encoding="utf-8"))
    assert old==json.loads(json.dumps(manifest)),"Existing manifest differs; no automatic overwrite."
else: OUT.write_text(json.dumps(manifest,indent=2)+"\n",encoding="utf-8")
print(json.dumps({"points":len(points),"frames":len(frames),"areas":len(areas),"loads":len(loads),"base_fixed":sum(p["fixed_base"] for p in points.values()),"mass_weight_kN":22000,
                  "expected":expected},indent=2))
