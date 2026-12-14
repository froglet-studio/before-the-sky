import json
s = open("page.html").read()
P = json.load(open("presets.json"))
s = s.replace("/*PRESETS*/null", json.dumps(P, separators=(",", ":")))
s = s.replace("/*MSET*/null", open("../mset/mset_atoms.json").read())
open("index.html", "w").write(s)
print(len(s))
