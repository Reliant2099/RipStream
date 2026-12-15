"use strict";
const assert=require("node:assert/strict");
const fs=require("node:fs");
const path=require("node:path");
const base=path.resolve(__dirname,"..");
const {recognize,handoff}=require("../Brave/links.js");
for (const folder of ["Firefox","Brave"]){
 const dir=path.join(base,folder);
 const manifest=require(path.join(dir,"manifest.json"));
 assert.equal(manifest.manifest_version,3);
 assert.equal(manifest.name,"Open in RipStream");
 assert.equal(manifest.action.default_title,manifest.name);
 assert.equal(manifest.version,require("../package.json").version);
 assert.match(manifest.description,/RipStream/);
 assert.deepEqual(manifest.permissions,["activeTab"]);
 for(const absent of ["background","host_permissions","content_scripts","optional_permissions","externally_connectable","web_accessible_resources"]){
  assert.equal(manifest[absent],undefined);
 }
 assert.ok(manifest.description.length<=132);
 assert.equal(manifest.action.default_popup,"popup.html");
 if(folder==="Firefox") {
  assert.equal(manifest.browser_specific_settings.gecko.id,"open-in-cutroom@cutroom.local");
  assert.deepEqual(manifest.browser_specific_settings.gecko.data_collection_permissions.required,["browsingActivity"]);
  assert.equal(manifest.browser_specific_settings.gecko.strict_min_version,"140.0");
 } else assert.equal(manifest.browser_specific_settings,undefined);
 for(const [size,file] of Object.entries(manifest.icons)) {
  const img=fs.readFileSync(path.join(dir,file));
  assert.equal(img.readUInt32BE(16),Number(size));assert.equal(img.readUInt32BE(20),Number(size));
 }
 for(const file of ["popup.html","popup.js","links.js","popup.css"]) assert.deepEqual(fs.readFileSync(path.join(dir,file)),fs.readFileSync(path.join(base,"Brave",file)));
}
const clip="clip0000001", pl="PLAbcd0123456789", channel="UC0123456789abcdefghijkl";
const yt="https://www.youtube.com/", one=yt+"watch?v="+clip, list=yt+"playlist?list="+pl;
let accepted=0, denied=0;
function check(input,video,batch){
 const url="https://"+input;
 const result=recognize(url);
 assert.ok(result,input);
 for(const [mode,target] of [["video",video],["batch",batch]]){
  assert.equal(result[mode],target,input);
  const output=handoff(mode,url);
  if(!target) {assert.equal(output,null);continue;}
  assert.equal(output,"cutroom://open/?mode="+mode+"&url="+encodeURIComponent(target),input);
  assert.equal(handoff(mode,target),output,input);
  assert.equal(new URL(output).searchParams.get("url"),target);
  accepted++;
 }
}
for(const prefix of ["youtu.be/","youtube.com/watch?v=","music.youtube.com/watch?v=","www.youtube.com/shorts/","m.youtube.com/live/","youtube-nocookie.com/embed/","youtube.com/v/"]) {
 check(prefix+clip+(prefix.includes("?")?"&":"?")+"list="+pl+"&si=tracking#bad",one,list);
}
check("youtube.com/watch?v="+clip+"&list=RD"+clip,one);
check("youtube.com/playlist?list="+pl+"&si=x",undefined,list);
for (const id of ["WL","LL"]) {
 const personal=yt+"playlist?list="+id;
 check("youtube.com/playlist?list="+id+"&si=tracking",undefined,personal);
 check("m.youtube.com/watch?v="+clip+"&list="+id+"&index=2",one,personal);
}
check("youtube.com/@Artist/streams",undefined,yt+"@Artist");
check("youtube.com/%40caf%C3%A9/shorts",undefined,yt+"@caf%C3%A9");
check("youtube.com/user/artist/videos",undefined,yt+"user/artist");
check("studio.youtube.com/channel/"+channel+"/videos/upload?filter=private",undefined,yt+"channel/"+channel);
check("studio.youtube.com/video/"+clip+"/edit",one);
check("studio.youtube.com/playlist/"+pl+"/edit",undefined,list);
check("studio.youtube.com/playlist/"+pl+"/videos?filter=private",undefined,list);
check("facebook.com/foo/videos/title/12345/?reference=user","https://www.facebook.com/foo/videos/12345/");
check("m.facebook.com/watch/?v=1234567&fbclid=foo","https://www.facebook.com/watch/?v=1234567");
check("facebook.com/groups/sample/permalink/12345678","https://www.facebook.com/groups/sample/permalink/12345678/");
check("fb.watch/test/","https://fb.watch/test/");
check("facebook.com/reels/12345","https://www.facebook.com/reel/12345");
check("m.instagram.com/name/reels/Xabcd-123/?igsh=x","https://www.instagram.com/reel/Xabcd-123/");
check("twitter.com/sample/status/123/video/1?other=x","https://x.com/sample/status/123/video/1");
check("tiktok.com/@example/video/12345?ui=x","https://www.tiktok.com/@example/video/12345");
check("tiktok.com/@example/collection/Own%20Videos-12345",undefined,"https://www.tiktok.com/@example/collection/Own%20Videos-12345");
check("tiktok.com/@example",undefined,"https://www.tiktok.com/@example");
check("vimeo.com/showcase/12234",undefined,"https://vimeo.com/showcase/12234");
check("vimeo.com/channels/staffpicks",undefined,"https://vimeo.com/channels/staffpicks");
check("vimeo.com/1234/abcd123456?ts=13","https://player.vimeo.com/video/1234?h=abcd123456");
for(const bad of [null,undefined,"","file:///tmp.jpg","javascript:alert(0)", "https://youtube.com.evil.org/@X",
  "https://evil.org@youtube.com/@x","https://youtube.com:123/@x","https://youtube.com/@a%2fb",
  "https://youtube.com/@a%5cb", "https://youtube.com/@a%00", "https://youtube.com/@bad%","https://www.youtube.com/watch?v=undefined",
  one+"&v="+clip,list+"&list="+pl,yt+"playlist?list=RDMM",yt+"@example/live",yt+"c/../@foo",yt+"@a\n",
  yt+"playlist?list=WLmore",yt+"playlist?list=LL%0A",yt+"playlist?list=WL&list=LL",yt+"playlist?list=ll",
  "https://studio.youtube.com.example.org/video/"+clip+"/edit","https://studio.youtube.com/video/short/edit",
  "https://studio.youtube.com/playlist/RD"+clip+"/edit","https://studio.youtube.com/playlist/"+pl+"/videos/more",
  "https://studio.youtube.com/channel/UCinvalid/videos","https://tiktok.com/@name/collection/foo%2Fbar-12345",
  "https://instagram.com/reel/audio","https://youtube.com/feed/subscriptions","https://x.com/profile",
  "https://www.facebook.com/","chrome://extensions", "https://localhost:1234/?v="+clip, "https://youtube.com/@"+"x".repeat(9000)]) {
 assert.equal(recognize(bad),null,bad);
 assert.equal(handoff("video",bad),null);
 assert.equal(handoff("batch",bad),null);
 denied++;
}
for(const badMode of ["video&url=unsafe","alldownload","__proto__","batch#"])assert.equal(handoff(badMode,one),null);
console.log(accepted+" canonical handoff cases, "+denied+" invalid URLs, unsupported modes and both manifests passed.");
