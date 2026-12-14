// The same 96 px Windows export hotspots are used in this static web preview.
const spots = {"maruko":{"arrow":[4,4],"text":[23,23],"link":[19,5],"wait":[23,23],"pen":[5,40],"no":[23,23]},"milk":{"arrow":[3,5],"text":[6,22],"link":[3,8],"wait":[48,59],"pen":[4,31],"no":[51,60]},"bear":{"arrow":[7,8],"text":[12,23],"link":[5,6],"wait":[76,14],"pen":[4,87],"no":[16,18]},"miffy":{"arrow":[4,3],"text":[17,17],"link":[8,2],"wait":[13,13],"pen":[11,27],"no":[14,12]},"girls":{"arrow":[3,2],"text":[7,17],"link":[2,3],"wait":[13,12],"pen":[7,33],"no":[13,14]},"naiwa":{"arrow":[6,6],"text":[48,48],"link":[6,6],"wait":[28,51],"pen":[6,6],"no":[47,46]}};
spots.dog = {
  Arrow:[6,3],IBeam:[7,20],Hand:[5,3],Wait:[18,13],NWPen:[5,37],No:[18,14],
  SizeWE:[48,45],SizeNS:[48,48],SizeNWSE:[48,48],SizeNESW:[48,48],SizeAll:[48,48],Crosshair:[16,16],
  Help:[8,3],AppStarting:[5,3],UpArrow:[9,4],Pin:[13,29],Person:[13,8]
};
const names = {dog:'大笨狗',maruko:'樱桃小丸子',milk:'奶茶鼠 2.0',bear:'轻松熊',miffy:'米菲 Miffy',girls:'飞天小女警',naiwa:'奶蛙'};
const groups = [
  ["Arrow","IBeam","Hand","Wait","NWPen","No"],
  ["SizeWE","SizeNS","SizeNWSE","SizeNESW","SizeAll","Crosshair"],
  ["Help","AppStarting","UpArrow","Pin","Person"]
];
const legacyFiles = {Arrow:"arrow",IBeam:"text",Hand:"link",Wait:"wait",NWPen:"pen",No:"no"};
const roles = {
  Arrow:["正常选择","在空白处移动鼠标时显示"],
  IBeam:["文本选择","用竖线对准要编辑的文字"],
  Hand:["链接选择","悬停在可点击的链接上时显示"],
  Wait:["忙碌","程序正在处理任务时显示"],
  NWPen:["手写","在支持手写输入的区域显示"],
  No:["不可用","文件不能拖放到目标位置时显示"],
  SizeWE:["水平调整","左右拖动窗口边缘，改变宽度"],
  SizeNS:["垂直调整","上下拖动窗口边缘，改变高度"],
  SizeNWSE:["对角调整一","拖动窗口的左上角或右下角"],
  SizeNESW:["对角调整二","拖动窗口的右上角或左下角"],
  SizeAll:["移动","拖动选中的对象，改变它的位置"],
  Crosshair:["精确选择","用十字中心对准画布上的点"],
  Help:["帮助选择","在帮助模式下选择要了解的功能"],
  AppStarting:["后台运行","程序在后台工作时仍可继续操作"],
  UpArrow:["候选选择","部分程序用它选择候选项"],
  Pin:["位置选择","在支持的应用中标记地点"],
  Person:["人员选择","在支持的应用中选择联系人"]
};
const groupPicker = document.getElementById("groups");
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
  const prompt=document.getElementById("prompt");
  prompt.textContent=isTouch.matches?"轻点图案看用途":"移到图案上试一试";
  prompt.hidden=theme==="dog";
  groupPicker.hidden=document.getElementById("count").hidden=theme!=="dog";
  for (const b of themes.children) b.setAttribute("aria-pressed",String(b.dataset.id===theme));
  showGroup(theme,0);
}
function showGroup(theme,index){
  for(const b of groupPicker.children) b.setAttribute("aria-pressed",String(b===groupPicker.children[index]));
  note.textContent=theme==="dog" ? (isTouch.matches?"轻点图案看用途":"移到图案上试一试")+" · 点击头像换主题" : "点击头像切换主题 · 网页仅展示静态帧";
  cards.setAttribute("aria-label",names[theme]+" · "+groupPicker.children[index].textContent+"指针");
  cards.replaceChildren();
  for (const key of groups[index]){
    const [title,description]=roles[key];
    const id=theme==="dog"?key:legacyFiles[key];
    const src="tiles/"+theme+"/"+id+".png";
    const [x,y]=spots[theme][id];
    const b=makeButton(title,"slot",src);
    b.append(title);
    b.style.cursor="url('"+src+"') "+x+" "+y+", auto";
    b.onclick=()=>{
      const prev=cards.querySelector("[data-chosen]");
      if(prev)prev.removeAttribute("data-chosen");
      b.dataset.chosen="yes";
      note.textContent=title+" · "+description;
    };
    cards.append(b);
  }
}
Array.from(groupPicker.children).forEach((button,index)=>{
  button.onclick=()=>showGroup("dog",index);
});
for (const [id,name] of Object.entries(names)){
  const b=makeButton(name,"theme","tiles/"+id+"/"+(id==="dog"?"Arrow":"arrow")+".png");
  b.dataset.id=id;
  b.title=name;
  b.onclick=()=>choose(id);
  themes.append(b);
}
const initial=new URLSearchParams(location.search).get("theme");
choose(Object.hasOwn(names,initial)?initial:"dog");
