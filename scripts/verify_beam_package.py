"""Independent optional parser witness: requires ezdxf, standard-library XML.
Generate synthetic fixture package via HELPER_CAD_WITNESS=/path/to/file.zip dotnet run
--project src/ReconstructedBeamChecks/ReconstructedBeamChecks.csproj -c Release
then python scripts/verify_beam_package.py /path/to/file.zip.
"""
import hashlib
import io
import json
import sys
import xml.etree.ElementTree as ET
import zipfile
import ezdxf

with zipfile.ZipFile(sys.argv[1]) as package:
    manifest = json.loads(package.read("manifest.json"))
    assert len(manifest["Files"]) + 1 == len(package.namelist())
    for entry in manifest["Files"]:
        raw = package.read(entry["File"])
        assert len(raw) == entry["Bytes"]
        assert hashlib.sha256(raw).hexdigest().upper() == entry["Sha256"]
        if entry["File"].endswith(".svg"):
            assert ET.fromstring(raw).tag == "{http://www.w3.org/2000/svg}svg"
    for name in ["plan.dxf", "longitudinal.dxf", "combined-plan-longitudinal-sections.dxf"]:
        drawing = ezdxf.read(io.StringIO(package.read(name).decode("utf-8")))
        audit = drawing.audit()
        print(name, "units", drawing.units, "entities", len(drawing.modelspace()),
              "errors", len(audit.errors), "fixes", len(audit.fixes))
        assert drawing.units == 4 and len(drawing.modelspace()) > 0
        assert not audit.errors and not audit.fixes
