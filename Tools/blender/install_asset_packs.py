"""Install MakeHuman asset pack zips into MPFB's user data dir.
Usage: blender -b --python Tools/blender/install_asset_packs.py -- pack1.zip pack2.zip ...
"""
import sys
from bl_ext.blender_org.mpfb.services.assetservice import AssetService
from bl_ext.blender_org.mpfb.services.locationservice import LocationService

zips = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
target = LocationService.get_user_data()
print("MPFB user data:", target)
for z in zips:
    err = AssetService.check_asset_pack_zip(z)
    if err and err not in ("STRUCTURE", "MACOS"):
        print("SKIP", z, err)
        continue
    res = AssetService.fix_and_extract_asset_pack_zip(z, target)
    print("INSTALLED" if res is None else "FAILED " + str(res), z)
AssetService.rescan_pack_metadata()
print("Packs:", AssetService.get_pack_names())
