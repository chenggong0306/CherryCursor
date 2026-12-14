// The same 96 px Windows export hotspots are used in this static web preview.
const spots = {"maruko":{"arrow":[4,4],"text":[23,23],"link":[19,5],"wait":[23,23],"pen":[5,40],"no":[23,23]},"milk":{"arrow":[3,5],"text":[6,22],"link":[3,8],"wait":[48,59],"pen":[4,31],"no":[51,60]},"bear":{"arrow":[7,8],"text":[12,23],"link":[5,6],"wait":[76,14],"pen":[4,87],"no":[16,18]},"miffy":{"arrow":[4,3],"text":[17,17],"link":[8,2],"wait":[13,13],"pen":[11,27],"no":[14,12]},"girls":{"arrow":[3,2],"text":[7,17],"link":[2,3],"wait":[13,12],"pen":[7,33],"no":[13,14]},"naiwa":{"arrow":[6,6],"text":[48,48],"link":[6,6],"wait":[28,51],"pen":[6,6],"no":[47,46]}};
const names = {maruko:'樱桃小丸子',milk:'奶茶鼠 2.0',bear:'轻松熊',miffy:'米菲 Miffy',girls:'飞天小女警',naiwa:'奶蛙'};
const labels = {arrow:'正常选择',text:'文本选择',link:'链接选择',wait:'忙碌',pen:'手写',no:'不可用'};
const cards = document.getElementById("cards");
const themes = document.getElementById("themes");
const isTouch = window.matchMedia("(hover: none)");
const note = document.getElementById("hint");
const share = document.getElementById("share");
const shareLabel = share.querySelector("span");
const shareUrl = document.getElementById("share-url");
let clearMessage;
share.hidden=false;
share.onclick=async()=>{
  const link=shareUrl.value;
  try{
    await navigator.clipboard.writeText(link);
    if(shareUrl.value!==link)return;
    shareLabel.textContent="链接已复制";
    clearTimeout(clearMessage);
    clearMessage=setTimeout(()=>shareLabel.textContent="复制主题链接",2300);
  }catch{
    if(shareUrl.value!==link)return;
    shareLabel.textContent="请手动复制";
    shareUrl.hidden=false;
    shareUrl.select();
  }
};
function makeButton(label,css,pic){
  const b=document.createElement("button");
  b.type="button";
  b.className=css;
  b.setAttribute("aria-label",label);
  const img=document.createElement("img");
  img.width=img.height=96;
  img.alt="";
  img.src=pic;
  img.draggable=false;
  b.append(img);
  return b;
}
function choose(theme) {
  const url=new URL(document.querySelector('link[rel=canonical]').href);
  url.searchParams.set("theme",theme);
  url.hash="preview";
  shareUrl.hidden=true;
  shareUrl.value=url.href;
  shareLabel.textContent="复制主题链接";
  document.getElementById("name").textContent=names[theme];
  document.getElementById("prompt").textContent=isTouch.matches?"轻点图案看用途":"移到图案上试一试";
  note.textContent="点击头像切换主题 · 网页仅展示静态帧";
  for (const b of themes.children) b.setAttribute("aria-pressed",String(b.dataset.id===theme));
  cards.replaceChildren();
  for (const [id,title] of Object.entries(labels)){
    const src="tiles/"+theme+"/"+id+".png";
    const [x,y]=spots[theme][id];
    const b=makeButton(title,"slot",src);
    b.append(title);
    b.style.cursor="url('"+src+"') "+x+" "+y+", auto";
    b.onclick=()=>{
      const prev=cards.querySelector("[data-chosen]");
      if(prev)prev.removeAttribute("data-chosen");
      b.dataset.chosen="yes";
      note.textContent={arrow:"正常选择 · 在空白处移动鼠标时显示",text:"文本选择 · 用竖线对准要编辑的文字",link:"链接选择 · 悬停在可点击的链接上时显示",wait:"忙碌 · 程序正在处理任务时显示",pen:"手写 · 在支持手写输入的区域显示",no:"不可用 · 文件不能拖放到目标位置时显示"}[id];
    };
    cards.append(b);
  }
}
for (const [id,name] of Object.entries(names)){
  const b=makeButton(name,"theme","tiles/"+id+"/arrow.png");
  b.dataset.id=id;
  b.title=name;
  b.onclick=()=>choose(id);
  themes.append(b);
}
const initial=new URLSearchParams(location.search).get("theme");
choose(Object.hasOwn(names,initial)?initial:"maruko");
