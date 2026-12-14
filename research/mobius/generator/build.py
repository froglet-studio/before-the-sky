import json
s = open("page.html").read()
P = json.load(open("presets.json"))
s = s.replace("/*PRESETS*/null", json.dumps(P, separators=(",", ":")))
s = s.replace("/*MSET*/null", '{"mirror":' + open("../mset/mset_mirror.json").read() + ',"i":' + open("../mset/mset_i.json").read() + "}")
open("index.html", "w").write(s)
print(len(s))
