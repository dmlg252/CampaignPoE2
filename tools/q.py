import struct,sys,collections
sys.stdout.reconfigure(encoding='utf-8')
class T:
    def __init__(s,n):
        s.b=open(f'out/{n}.bin','rb').read(); s.n=struct.unpack_from('<i',s.b)[0]
        s.m=s.b.find(b'\xbb'*8); s.size=(s.m-4)//s.n
    def i32(s,r,o): return struct.unpack_from('<i',s.b,4+r*s.size+o)[0]
    def i64(s,r,o): return struct.unpack_from('<q',s.b,4+r*s.size+o)[0]
    def str(s,r,o):
        p=s.m+s.i64(r,o); e=p
        while s.b[e:e+2]!=b'\0\0' and e<len(s.b): e+=2
        return s.b[p:e].decode('utf-16-le','replace')
    def list(s,r,o):
        n,off=s.i64(r,o),s.i64(r,o+8)
        return [struct.unpack_from('<q',s.b,s.m+off+16*i)[0] for i in range(n)]
q,qs,fl=T('quest'),T('queststates'),T('questflags')
Q=collections.defaultdict(list)
for r in range(qs.n):
    Q[qs.i64(r,0)].append((qs.i32(r,16),[fl.str(i,0) for i in qs.list(r,20)],qs.str(r,61),qs.str(r,52),qs.str(r,89)))
