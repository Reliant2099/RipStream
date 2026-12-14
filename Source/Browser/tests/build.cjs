"use strict";
const fs = require("node:fs");
const path = require("node:path");
const sharp = require("sharp");
const folders = ["Brave","Firefox"].map(name => path.resolve(__dirname, "..", name));
const svg = Buffer.from(`<svg xmlns="http://www.w3.org/2000/svg" width="128" height="128" viewBox="0 0 64 64">
  <rect x="1" y="1" width="62" height="62" rx="17" fill="#79f2c2" stroke="#173b32" stroke-width="1.5"/>
  <path d="M13 26v12 M22 17v30" stroke="#102e28" stroke-width="5.5" stroke-linecap="round"/>
  <path d="M31 18Q31 13 35 16L52 29Q56 32 52 35L35 48Q31 51 31 46Z" fill="#102e28"/>
</svg>`);
(async () => {
  for (const name of ["links.js","popup.html","popup.css","popup.js"]) {
    fs.copyFileSync(path.join(folders[0],name),path.join(folders[1],name));
  }
  for (const folder of folders) {
    fs.mkdirSync(path.join(folder, "icons"),{recursive:true});
    for (const size of [16,32,48,128]) {
      await sharp(svg).resize(size,size).png().toFile(path.join(folder,"icons",size+".png"));
    }
  }
})();
