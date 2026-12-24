struct Params { count:u32, bins:u32 };
struct Bucket { minimum:u32, maximum:u32, known:u32, unknown:u32 };
@group(0) @binding(0) var<storage,read> samples:array<u32>;
@group(0) @binding(1) var<storage,read_write> results:array<Bucket>;
@group(0) @binding(2) var<uniform> params:Params;
var<workgroup> lo:array<u32,64>;
var<workgroup> hi:array<u32,64>;
var<workgroup> known:array<u32,64>;
var<workgroup> unknown:array<u32,64>;
// Quotient/remainder decomposition avoids count*bin overflow; remainder*bin <= 4096^2.
fn boundary(b:u32)->u32 { return (params.count/params.bins)*b + ((params.count%params.bins)*b)/params.bins; }
@compute @workgroup_size(64) fn reduce(@builtin(workgroup_id) group:vec3u,@builtin(local_invocation_index) lane:u32) {
 let start=boundary(group.x); let end=boundary(group.x+1u);
 var minimum=0xffffffffu; var maximum=0u;
 var k=0u; var u=0u;
 for(var i=start+lane;i<end;i+=64u) {
  let bits=samples[i];
  // Integer classification deliberately avoids floating NaN optimizer assumptions.
  if((bits&0x7f800000u)==0x7f800000u && (bits&0x007fffffu)!=0u) { u+=1u; }
  else { var value=bits; if((value&0x7fffffffu)==0u){value=0u;}
   // Monotonic IEEE binary32 key also preserves subnormals on GPUs that flush float arithmetic.
   let key=select(value^0x80000000u,~value,(value&0x80000000u)!=0u); minimum=min(minimum,key); maximum=max(maximum,key); k+=1u; }
 }
 lo[lane]=minimum; hi[lane]=maximum; known[lane]=k; unknown[lane]=u;
 workgroupBarrier();
 for(var stride=32u;stride>0u;stride/=2u) {
  if(lane<stride) { lo[lane]=min(lo[lane],lo[lane+stride]); hi[lane]=max(hi[lane],hi[lane+stride]); known[lane]+=known[lane+stride]; unknown[lane]+=unknown[lane+stride]; }
  workgroupBarrier();
 }
 if(lane==0u) {
  var result=Bucket(select(lo[0]^0x80000000u,~lo[0],(lo[0]&0x80000000u)==0u),select(hi[0]^0x80000000u,~hi[0],(hi[0]&0x80000000u)==0u),known[0],unknown[0]);
  if(result.known==0u) {result.minimum=0x7fc00000u; result.maximum=0x7fc00000u;}
  else {if((result.minimum&0x7fffffffu)==0u){result.minimum=0u;} if((result.maximum&0x7fffffffu)==0u){result.maximum=0u;}}
  results[group.x]=result;
 }
}
