"""Предпросмотр геометрии сцены без Unity (WebGL). Это не кадр из игры: материалы и свет упрощены.

python tools/preview/render.py build/scene.json build/preview.png [kit|stage]
"""
import json
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright

PAGE = """<canvas id=c width=1920 height=1080 style="width:1920px;height:1080px"></canvas><style>body{margin:0}</style><script>
function draw(parts, cam){
 const S={Shell:[.2,.12,.55,.7],Metal:[.6,.63,.7,1],Skin:[.88,.88,.86,.2],Cymbal:[.95,.68,.24,1],Rubber:[.07,.07,.09,.3],Wood:[.45,.24,.1,.4],Dark:[.06,.065,.1,.35],Glow:[.15,.65,1,-1]};
 const pads={kick:[1,.42,.3],snare:[.2,.75,1],hihat:[1,.8,.3],tom:[.65,.45,1],crash:[.4,1,.65]};
 const g=document.getElementById('c').getContext('webgl',{antialias:true,preserveDrawingBuffer:true});
 if(!g) return 'нет WebGL';
 const sh=(t,s)=>{const x=g.createShader(t);g.shaderSource(x,s);g.compileShader(x);if(!g.getShaderParameter(x,g.COMPILE_STATUS))throw g.getShaderInfoLog(x);return x};
 const p=g.createProgram();
 g.attachShader(p,sh(g.VERTEX_SHADER,'attribute vec3 a,n;uniform vec3 e,r,u,f;uniform float z,s;varying vec3 P,N;void main(){P=a;N=n;vec3 d=a-e;float w=dot(d,f);gl_Position=vec4(dot(d,r)*z/s,dot(d,u)*z,(w*1.004-.1),w);}'));
 g.attachShader(p,sh(g.FRAGMENT_SHADER,`precision highp float;varying vec3 P,N;uniform vec3 e;uniform vec4 c;
 vec3 L(vec3 l,vec3 col,float i,vec3 n,vec3 v){vec3 d=l-P;float q=dot(d,d);d/=sqrt(q);float k=i/(1.+q*.25);vec3 h=normalize(d+v);return col*k*(c.rgb*max(dot(n,d),0.)+vec3(c.a*.9)*mix(vec3(1),c.rgb,.6)*pow(max(dot(n,h),0.),40.));}
 void main(){if(c.a<0.){gl_FragColor=vec4(pow(c.rgb,vec3(.6)),1);return;}vec3 n=normalize(N),v=normalize(e-P);if(dot(n,v)<0.)n=-n;
 vec3 o=c.rgb*(.10+.06*n.y)+L(vec3(.6,3.2,-1.2),vec3(1,.86,.62),4.,n,v)+L(vec3(-2.4,2.2,1.8),vec3(.2,.55,1),3.5,n,v)+L(vec3(2.4,2.2,1.8),vec3(.6,.3,1),3.5,n,v);
 o=mix(o,vec3(.004,.005,.014),clamp((length(e-P)-7.)/12.,0.,.8));gl_FragColor=vec4(pow(o,vec3(.4545)),1);}`));
 g.linkProgram(p);g.useProgram(p);g.enable(g.DEPTH_TEST);g.clearColor(.03,.035,.07,1);g.clear(g.COLOR_BUFFER_BIT|g.DEPTH_BUFFER_BIT);
 const sub=(a,b)=>a.map((x,i)=>x-b[i]),nr=a=>{const l=Math.hypot(...a);return a.map(x=>x/l)},cr=(a,b)=>[a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]];
 const f=nr(sub(cam.at,cam.eye)),r=nr(cr([0,1,0],f)),u=cr(f,r),U=n=>g.getUniformLocation(p,n);
 g.uniform3fv(U('e'),cam.eye);g.uniform3fv(U('f'),f);g.uniform3fv(U('r'),r);g.uniform3fv(U('u'),u);g.uniform1f(U('z'),cam.zoom);g.uniform1f(U('s'),16/9);
 for(const m of parts){for(const [n,d] of [['a',m.positions],['n',m.normals]]){g.bindBuffer(g.ARRAY_BUFFER,g.createBuffer());g.bufferData(g.ARRAY_BUFFER,new Float32Array(d),g.STATIC_DRAW);const l=g.getAttribLocation(p,n);g.enableVertexAttribArray(l);g.vertexAttribPointer(l,3,g.FLOAT,false,0,0);}
  g.bindBuffer(g.ELEMENT_ARRAY_BUFFER,g.createBuffer());g.bufferData(g.ELEMENT_ARRAY_BUFFER,new Uint16Array(m.triangles),g.STATIC_DRAW);
  let c=S[m.finish];if(m.name.endsWith('-hoop')&&pads[m.instrument])c=[...pads[m.instrument],.8];g.uniform4fv(U('c'),c);g.drawElements(g.TRIANGLES,m.triangles.length,g.UNSIGNED_SHORT,0);}
 return 'ошибка WebGL: '+g.getError();
}</script>"""
CAMERAS = {
    "kit": {"eye": [-0.9, 1.75, -0.95], "at": [0.0, 0.68, 0.6], "zoom": 1.55},
    "stage": {"eye": [0.0, 1.75, -1.9], "at": [0, 1.35, 3], "zoom": 1.25},
}

parts = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8"))
camera = CAMERAS[sys.argv[3] if len(sys.argv) > 3 else "kit"]
with sync_playwright() as p:
    browser = p.chromium.launch(channel="msedge", args=["--enable-unsafe-swiftshader"])
    page = browser.new_page(viewport={"width": 1920, "height": 1080})
    page.set_content(PAGE)
    print(page.evaluate("([parts, camera]) => draw(parts, camera)", [parts, camera]))
    page.locator("#c").screenshot(path=sys.argv[2])
    browser.close()
