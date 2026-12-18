"""Read a torch .pth zip without torch and without running any pickled code.
Every GLOBAL becomes an inert placeholder; tensors are rebuilt from raw storage bytes."""
import pickle, zipfile, numpy as np, sys, json

class Obj:
    def __init__(self, name, args=()):
        self.name, self.args, self.state = name, args, None
    def __repr__(self): return f"<{self.name}>"

class EDict(dict):
    def __setstate__(self, st): self.update(st)
_cls = {}
def Glob(mod, name):
    full = f"{mod}.{name}"
    if full == "collections.OrderedDict": return dict
    if full == "easydict.EasyDict": return EDict
    if full in ("__builtin__.set", "builtins.set"): return set
    if full not in _cls:
        def __init__(self, *a): Obj.__init__(self, full, a)
        def __new__(c, *a, **k): o = object.__new__(c); o.name, o.args, o.state = full, a, None; return o
        _cls[full] = type(name, (Obj,), {"__init__": __init__, "__new__": __new__, "full": full})
    return _cls[full]

DT = {"FloatStorage": np.float32, "DoubleStorage": np.float64, "LongStorage": np.int64,
      "IntStorage": np.int32, "BoolStorage": np.bool_}

def load(path):
    z = zipfile.ZipFile(path)
    names = z.namelist()
    root = names[0].split("/")[0]
    store = {}
    class U(pickle.Unpickler):
        def find_class(self, mod, name):
            return Glob(mod, name)
        def persistent_load(self, pid):
            _, stype, key, loc, numel = pid
            if key not in store:
                raw = z.read(f"{root}/data/{key}")
                store[key] = np.frombuffer(raw, DT[stype.full.split('.')[-1]]).copy()
            return store[key]
    o = U(z.open(f"{root}/data.pkl")).load()
    return o

def tensor(o):
    if isinstance(o, Obj) and o.name.endswith("_rebuild_tensor_v2"):
        st, off, size, stride = o.args[:4]
        n = int(np.prod(size)) if size else 1
        flat = st[off:off + (max((s - 1) * t for s, t in zip(size, stride)) + 1 if size else 1)]
        return np.lib.stride_tricks.as_strided(flat, shape=size, strides=[t * flat.itemsize for t in stride]).copy() if size else flat[:1].reshape(())
    if isinstance(o, Obj) and o.name.endswith("Parameter"):
        return tensor(o.args[0])
    return None

def walk(o, depth=0, key="", out=None):
    pad = "  " * depth
    t = tensor(o)
    if t is not None:
        print(f"{pad}{key}: tensor{list(t.shape)} {np.round(t.ravel()[:8], 4).tolist()}"); return
    if isinstance(o, Obj):
        st = o.state
        print(f"{pad}{key}: {o.name}")
        if st is None and isinstance(getattr(o,'__dict__',None),dict):
            st = {k:v for k,v in o.__dict__.items() if k not in ('name','args','state')} or None
        if isinstance(st, dict):
            for k, v in st.items():
                if k.startswith("_") and k not in ("_parameters", "_buffers", "_modules", "_prob"): continue
                walk(v, depth + 1, k)
        return
    if isinstance(o, dict):
        print(f"{pad}{key}: dict"); [walk(v, depth + 1, str(k)) for k, v in o.items()]; return
    if isinstance(o, (list, tuple)) and len(o) < 50:
        print(f"{pad}{key}: {type(o).__name__}[{len(o)}]"); [walk(v, depth + 1, str(i)) for i, v in enumerate(o)]; return
    print(f"{pad}{key}: {o!r}"[:200])

# BUILD sets state on our placeholder
def _setstate(self, st): self.state = st
Obj.__setstate__ = _setstate
if __name__ == "__main__":
    walk(load(sys.argv[1]))
