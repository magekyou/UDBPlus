const assert = require("node:assert/strict");
const data=require("fs").readFileSync(require("path").join(__dirname,"Overlook.wad"));
assert.equal(data.toString("ascii",0,4),"PWAD");
const dir=data.readInt32LE(8);
assert.equal(dir+48,data.length);
for(const [i,n] of ["MAP01","TEXTMAP","ENDMAP"].entries())
  assert.equal(data.toString("ascii",dir+16*i+8,dir+16*i+16).replace(/\0/g,""),n);
const text=data.toString("ascii",data.readInt32LE(dir+16),dir);
const blocks=name=>Array.from(text.matchAll(new RegExp("\\b"+name+"\\s*\\{([^}]*)\\}","g")),m=>
 Object.fromEntries(Array.from(m[1].matchAll(/(\w+)\s*=\s*([^;]+);/g),p=>[p[1],JSON.parse(p[2])])));
const verts=blocks("vertex"), lines=blocks("linedef"), sides=blocks("sidedef"), sectors=blocks("sector"), actors=blocks("thing");
assert.equal(actors.filter(t=>t.type===3001).length,20);
assert.equal(actors.filter(t=>t.type===1).length,1);
assert.equal(sectors.length,12);
assert.equal(new Set(verts.map(v=>v.x+","+v.y)).size,verts.length);
const adj=sectors.map(()=>new Set()), edges=sectors.map(()=>new Map());
for(const l of lines){
 const a=sides[l.sidefront].sector,b=sides[l.sideback]?.sector;
 assert(!edges[a].has(l.v1)); edges[a].set(l.v1,l.v2);
 if(b!==undefined){
  assert(l.twosided&&!l.blocking);
  assert(!edges[b].has(l.v2));edges[b].set(l.v2,l.v1);
  adj[a].add(b);adj[b].add(a);
 }else assert(l.blocking);
 if(l.special){
  assert(l.playeruse&&l.repeatspecial);
  assert.equal(sectors[b].id,l.arg0);
  assert.equal(l.special,b===1?62:12);
 }
}
for(const loop of edges){
 let first=loop.keys().next().value, v=first,area=0;
 const used=new Set();
 do{
  assert(!used.has(v));used.add(v);
  const a=verts[v]; v=loop.get(v);const b=verts[v];
  area+=a.x*b.y-a.y*b.x;
 }while(v!==first);
 assert.equal(used.size,loop.size);assert(area<0);
}
function cross(a,b,c){return (b.x-a.x)*(c.y-a.y)-(c.x-a.x)*(b.y-a.y)}
for(const l of lines){
 const a=verts[l.v1],b=verts[l.v2];
 for(const c of verts) if(c!==a&&c!==b&&cross(a,b,c)===0)
  assert((c.x-a.x)*(c.x-b.x)+(c.y-a.y)*(c.y-b.y)>0);
 for(const r of lines){
  const c=verts[r.v1],d=verts[r.v2];
  assert(!(cross(a,b,c)*cross(a,b,d)<0&&cross(c,d,a)*cross(c,d,b)<0));
 }
}
for(const a of actors) for(const [i,j] of edges[0]){
 const v=verts[i],w=verts[j];
 assert(-cross(v,w,a)>=148*Math.hypot(v.x-w.x,v.y-w.y));
}
const reached=new Set([0]);for(const i of reached) for(const j of adj[i])reached.add(j);
assert.equal(reached.size,12);
assert.equal(lines.filter(l=>l.special===62).length,4);
assert.equal(lines.filter(l=>l.special===12).length,2);
for(const [i,a,b] of [[8,5,6],[9,5,7],[10,6,7]]) assert(adj[i].has(a)&&adj[i].has(b));
console.log("Verified",verts.length,"vertices,",lines.length,"lines, 12 closed connected sectors, 3 room links, 6 triggers and 21 things.");
