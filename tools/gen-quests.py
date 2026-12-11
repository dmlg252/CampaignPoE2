exec(open('q.py',encoding='utf-8').read())
import json,re
out=[];extra={}
for i,v in sorted(Q.items()):
    if not (0<=i<q.n): continue
    act=q.i32(i,8); name=q.str(i,12); qid=q.str(i,0)
    if not 1<=act<=6 or re.match(r'(Conquerors|Ritual|Incursion|Expedition|Endgame|Abyss|Delirium|Breach)',qid):
        # quest league/endgame: chỉ giữ tên (act 0) để chữ của nó trên bảng không bị gán cho quest phía trên
        if name and len(name)>=6: extra[name]={"id":qid,"act":0,"name":name,"steps":[]}
        continue
    steps={}
    for o,f,msg,txt,tracker in v:
        for msg in (msg,tracker):
            m=re.sub(r'<[^>]*>|[{}]','',msg).strip()
            if o>0 and m and not m.startswith("Quest Complete"): steps[(o,m)]=1
    if steps: out.append({"id":qid,"act":act,"name":name,"steps":[{"o":o,"m":m} for o,m in sorted(steps,reverse=True)]})
names={x['name'] for x in out}
out+=[v for k,v in extra.items() if k not in names]
json.dump(out,open(r'D:\Long\Code\CampaignPoE2\quests.json','w',encoding='utf-8'),ensure_ascii=False,separators=(',',':'))
with open('compact.txt','w',encoding='utf-8') as f:
    for x in out:
        f.write(f"## {x['id']} (act {x['act']}) {x['name']}\n"+''.join(f"{s['o']} {s['m']}\n" for s in x['steps']))
print(len(out), sum(len(x['steps']) for x in out), sorted(set(x['act'] for x in out)))
