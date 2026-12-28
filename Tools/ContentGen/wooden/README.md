# Wooden Room content

python -I fetch.py <vaults.json> <tex>          (vaults.json: https://api.polyhaven.com/vaults)
python -I fetch_models.py <models> <ids...>     (the ids used are in study.py)
blender -b --python export.py -- <tex> <models> ../../../Assets/_Project/Rooms/Wooden
study.py alone renders the concept image. All sources are Poly Haven, CC0.

New objects, made after the room (listed in Docs/OBJECTS.md):

blender -b --factory-startup --python build_objects.py -- <work dir> [--only wd_gear_model]
    models them, cuts them and writes Assets/Models/Modelled/wd_*/ (keeps the .meta files Unity made)
python show_object.py <out.png> <id> [percent] [samples] [degrees]            (needs bpy: pip install bpy)
    a picture from the finished files: whole on the left, in pieces on the right
python plan_objects/room_now.py <out.png> counter now [percent] [samples]     (needs bpy)
    a picture of the room with them in it

Then add the place to Assets/_Project/Data/Rooms/WoodenRoom.objects.json: x right, y away from the start, z up, in metres.
yaw 0 faces the door and turns to the left, so -90 faces into the room from the right wall. A price goes in
Data/Worlds/prices.json, the source in Data/credits.json. In Unity: Rage Room > Give Wooden Room Its Objects.
