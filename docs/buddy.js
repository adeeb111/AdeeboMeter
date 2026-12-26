/* The home page's gauge (25 Dec): the buddy stands under the logo's three arcs, in 3D, and the needle rises behind him.
   He follows the pointer, glances at the rows when a part is chosen and makes the face that fits its reading.
   No library: one small shader draws him. Where WebGL2 is missing the drawn gauge stays (.bud without .on). */
(function () {
"use strict";
function startBuddy(canvas) {
  const gl = canvas.getContext('webgl2', { alpha: true, premultipliedAlpha: true, antialias: false }); if (!gl) return null;
  const bye = new AbortController(), calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const VS = '#version 300 es\nin vec2 p;void main(){gl_Position=vec4(p,0.,1.);}', FS = `#version 300 es
  precision highp float; out vec4 o;
  uniform vec2 uSize; uniform float uPx; uniform vec2 uTilt; uniform vec3 uHead; uniform vec3 uPos; uniform float uNeedle, uSquash; uniform vec3 uGlow; uniform sampler2D uFace;
  const float R=.7; mat3 HM,TM;
  mat3 ry(float a){float s=sin(a),c=cos(a);return mat3(c,0.,-s,0.,1.,0.,s,0.,c);}
  mat3 rx(float a){float s=sin(a),c=cos(a);return mat3(1.,0.,0.,0.,c,s,0.,-s,c);}
  mat3 rz(float a){float s=sin(a),c=cos(a);return mat3(c,s,0.,-s,c,0.,0.,0.,1.);}
  float arc(vec3 p,float mid,float ha){float s=sin(mid),c=cos(mid);vec2 q=vec2(p.x*c+p.y*s,-p.x*s+p.y*c);float a=atan(q.y,q.x);vec2 e=1.46*vec2(cos(ha),sin(ha));q.y=abs(q.y);float d=abs(a)<ha?abs(length(q)-1.46):length(q-e);return length(vec2(d,p.z))-.108;}
  vec3 toHead(vec3 p){p-=uPos;p.y+=R;p.y/=1.-uSquash;p.xz/=1.+uSquash*.5;p.y-=R;return HM*p;}
  vec2 near(vec2 a,vec2 b){return a.x<b.x?a:b;}
  vec2 map(vec3 p){
    vec3 h=toHead(p); vec2 r=vec2((length(h)-R)*.9,1.);
    r=near(r,vec2(arc(p,2.635,.384),3.)); r=near(r,vec2(arc(p,1.5708,.408),4.)); r=near(r,vec2(arc(p,.507,.384),5.));
    float s=sin(uNeedle),c=cos(uNeedle); vec3 q=vec3(p.x*c-p.y*s,p.x*s+p.y*c,p.z+.1); float t=clamp(q.y,0.,1.26); r=near(r,vec2(length(vec3(q.x,q.y-t,q.z))-mix(.075,.042,t/1.26),6.));
    return r;}
  vec3 nrm(vec3 p){vec2 e=vec2(.0015,0.);return normalize(vec3(map(p+e.xyy).x-map(p-e.xyy).x,map(p+e.yxy).x-map(p-e.yxy).x,map(p+e.yyx).x-map(p-e.yyx).x));}
  float shade(vec3 p,vec3 l,float k){float r=1.,t=.04;for(int i=0;i<18;i++){float h=map(p+l*t).x;r=min(r,k*h/t);t+=clamp(h,.03,.25);if(r<.01||t>3.)break;}return clamp(r,0.,1.);}
  void main(){
    HM=rz(uHead.z)*rx(-uHead.y)*ry(-uHead.x); TM=ry(uTilt.x)*rx(uTilt.y);
    vec2 s=(gl_FragCoord.xy-vec2(uSize.x*.5,uPx*.8))/uPx; vec3 ro=TM*vec3(s*.12+vec2(0.,.4*.88),7.),rd=normalize(TM*vec3(s*.88-vec2(0.,.4*.88),-7.));
    /* a pane of glass at z=0 keeps its size, so he stands exactly over his button */
    rd=normalize(TM*vec3(s,0.)-ro);
    vec3 L=normalize(vec3(-.45,.8,.75)); float t=5.,mn=1.,hit=-1.; vec2 m;
    for(int i=0;i<56;i++){m=map(ro+rd*t);mn=min(mn,m.x);if(m.x<.0015){hit=m.y;break;}t+=m.x;if(t>9.)break;}
    float px=1./uPx; vec3 col=vec3(0.); float al=0.;
    { float tb=(-.32-ro.z)/rd.z; vec3 b=ro+rd*tb; float sh=1.-shade(b,L,5.); vec2 e=smoothstep(vec2(0.),vec2(.25),vec2(min(gl_FragCoord.x,uSize.x-gl_FragCoord.x),min(gl_FragCoord.y,uSize.y-gl_FragCoord.y))/uPx); al=sh*.17*e.x*e.y; }
    if(hit>0.||mn<px*1.2){
      if(hit<0.){t=5.;float best=1.,bt=5.;for(int i=0;i<56;i++){vec2 q=map(ro+rd*t);if(q.x<best){best=q.x;bt=t;m=q;}t+=max(q.x,.004);if(t>9.)break;}t=bt;hit=m.y;}
      vec3 p=ro+rd*t,n=nrm(p),v=-rd; float d=max(dot(n,L),0.),sh=mix(.45,1.,shade(p+n*.02,L,9.)),sky=.5+.5*n.y,rim=pow(1.-max(dot(n,v),0.),3.),sp=pow(max(dot(n,normalize(L+v)),0.),60.);
      vec3 c=vec3(1.); float g=0.;
      if(hit<1.5){c=vec3(.93,.955,1.);vec3 h=normalize(toHead(p));if(h.z>.05){vec4 f=texture(uFace,h.xy*.5+.5);c=mix(c,f.rgb/max(f.a,.001),f.a);}}
      else if(hit<3.5){c=vec3(.112,.89,.435);g=uGlow.x;} else if(hit<4.5){c=vec3(.975,.65,.075);g=uGlow.y;} else if(hit<5.5){c=vec3(1.,.195,.147);g=uGlow.z;}
      if(hit<1.5||hit>5.5)c=pow(c,vec3(1.6));
      col=c*(d*sh*.72+.36+.26*sky+g*.35)+vec3(.35,.55,1.)*rim*.16+sp*sh*.35;
      col=pow(clamp(col,0.,1.),vec3(1./2.2)); float a=m.x<.0015?1.:clamp(1.-mn/(px*1.2),0.,1.); o=vec4(col*a,a+al*(1.-a)); return; }
    o=vec4(0.,0.,0.,al);
  }`;
  const P = gl.createProgram(); for (const [k, s] of [[gl.VERTEX_SHADER, VS], [gl.FRAGMENT_SHADER, FS]]) { const x = gl.createShader(k); gl.shaderSource(x, s); gl.compileShader(x); if (!gl.getShaderParameter(x, gl.COMPILE_STATUS)) return null; gl.attachShader(P, x); }
  gl.linkProgram(P); gl.useProgram(P); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW); gl.enableVertexAttribArray(0); gl.bindAttribLocation(P, 0, 'p'); gl.linkProgram(P); gl.useProgram(P); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
  const U = n => gl.getUniformLocation(P, n), u = Object.fromEntries(['uSize', 'uPx', 'uTilt', 'uHead', 'uPos', 'uNeedle', 'uSquash', 'uGlow'].map(n => [n, U(n)]));

  /* his face is drawn flat, as in the app, and laid on the ball */
  const fc = document.createElement('canvas'); fc.width = fc.height = 256; const fx = fc.getContext('2d'); fx.scale(.5, .5); gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
  gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, true); gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true); for (const k of [gl.TEXTURE_WRAP_S, gl.TEXTURE_WRAP_T]) gl.texParameteri(gl.TEXTURE_2D, k, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
  const face = { smile: 1, open: 0, joy: 0, brow: 0, lid: 0, gx: 0, gy: 0 }, want = { smile: 1, open: 0, joy: 0, brow: 0 }, BLUE = '#1350d8';
  const paint = () => {
    const f = face; fx.clearRect(0, 0, 512, 512); fx.strokeStyle = fx.fillStyle = BLUE; fx.lineCap = 'round';
    for (const s of [-1, 1]) {
      const x = 256 + s * 76 + f.gx * 14, y = 222 + f.gy * 18;
      if (f.joy > .5) { fx.lineWidth = 24; fx.beginPath(); fx.moveTo(x - 36, y + 14); fx.quadraticCurveTo(x, y - 36, x + 36, y + 14); fx.stroke(); }
      else { fx.fillStyle = BLUE; fx.beginPath(); fx.ellipse(x, y, 33 + f.open * 4, Math.max(.1, 1 - f.lid) * (42 + f.open * 7), 0, 0, 7); fx.fill(); if (f.lid < .5) { fx.fillStyle = '#fff'; fx.beginPath(); fx.arc(x - 10 + f.gx * 5, y - 16, 11, 0, 7); fx.fill(); } }
      if (f.brow > .05) { fx.globalAlpha = f.brow; fx.lineWidth = 17; fx.beginPath(); fx.moveTo(x + s * 32, y - 56); fx.lineTo(x - s * 26, y - 78); fx.stroke(); fx.globalAlpha = 1; }
    }
    const mx = 256 + f.gx * 16, my = 322 + f.gy * 12; fx.fillStyle = BLUE;
    if (f.open > .4) { fx.beginPath(); fx.ellipse(mx, my + 8, 24 * f.open + 4, 30 * f.open, 0, 0, 7); fx.fill(); } else { fx.lineWidth = 24; fx.beginPath(); fx.moveTo(mx - 62, my - f.smile * 14); fx.quadraticCurveTo(mx, my + f.smile * 58, mx + 62, my - f.smile * 14); fx.stroke(); }
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, fc);
  };

  const cap = (a, l, h) => Math.max(l, Math.min(h, a)), MOOD = { good: [1, 0, 0, 0], joy: [1, 0, 1, 0], look: [.5, 0, 0, 0], bad: [-.55, 0, 0, 1], oh: [0, 1, 0, .4] };
  let W = 1, H = 1, px = 1, limit = 2, slow = 0, seen = true, on = false, last = 0, now = 'good', until = 0, hop = 0, touched = -1e9, blink = 0, nextBlink = 1500, readUntil = 0;
  const aim = { x: 0, y: 0 }, head = { x: 0, y: 0 }, hv = { x: 0, y: 0 }, nd = { a: -.9, v: 0, to: 0 };
  const set = (m, ms) => { [want.smile, want.open, want.joy, want.brow] = MOOD[m]; face.joy = m === 'joy' ? 1 : 0; until = ms ? performance.now() + ms : 0; };
  const size = () => { W = canvas.clientWidth; H = canvas.clientHeight; px = Math.min(devicePixelRatio || 1, limit); canvas.width = Math.round(W * px); canvas.height = Math.round(H * px); };
  const draw = (t = 0) => {
    const j = Math.sin(hop * Math.PI), k = H / 2.52 * px; paint(); gl.viewport(0, 0, canvas.width, canvas.height);
    gl.uniform2f(u.uSize, canvas.width, canvas.height); gl.uniform1f(u.uPx, k); gl.uniform2f(u.uTilt, -head.x * .16, head.y * .1);
    gl.uniform3f(u.uHead, head.x * .3, head.y * .3, -head.x * .1 - nd.a * .1 + (calm ? 0 : Math.sin(t * .0011) * .04)); gl.uniform3f(u.uPos, 0, j * .2, .12);
    gl.uniform1f(u.uNeedle, nd.a); gl.uniform1f(u.uSquash, (hop > 0 ? -Math.cos(hop * Math.PI * 2) * -.07 : 0) + (calm ? 0 : Math.sin(t * .0022) * .012));
    gl.uniform3f(u.uGlow, ...[-1.06, 0, 1.06].map(m => Math.exp(-(((nd.a - m) / .45) ** 2)))); gl.drawArrays(gl.TRIANGLES, 0, 3);
  };
  const still = () => { Object.assign(face, want); head.x = aim.x; head.y = aim.y; face.gx = aim.x; face.gy = aim.y; nd.a = nd.to; draw(); };
  const frame = t => {
    if (!seen || document.hidden || bye.signal.aborted) { on = false; return; }
    const real = t - last, dt = cap(real / 1000, 0, .04), k = Math.min(1, dt * 14); last = t;
    if (real > 30 && real < 400) { if (++slow > 40 && limit > 1) { limit -= .5; slow = 0; size(); } } else slow = Math.max(0, slow - .5);
    if (until && t > until) set(now);
    if (t < readUntil) { aim.x = Math.sin(t * .004) * .3; aim.y = .95; } else if (t - touched > 3500) { aim.x = Math.sin(t * .0006) * .6; aim.y = Math.sin(t * .0009) * .25 + .1; }
    for (const i in want) if (i !== 'joy') face[i] += (want[i] - face[i]) * k;
    if (t > nextBlink) { blink = t; nextBlink = t + 1800 + Math.random() * 3600; } const b = (t - blink) / 170; face.lid = b > 0 && b < 1 ? Math.sin(b * Math.PI) : 0;
    for (const i of ['x', 'y']) { hv[i] += ((aim[i] - head[i]) * 70 - hv[i] * 13) * dt; head[i] += hv[i] * dt; }
    face.gx += (cap(aim.x + (aim.x - head.x), -1, 1) - face.gx) * k; face.gy += (cap(aim.y + (aim.y - head.y), -1, 1) - face.gy) * k;
    nd.v += ((nd.to + Math.sin(t * .0021) * .025 - nd.a) * 90 - nd.v * 9) * dt; nd.a = cap(nd.a + nd.v * dt, -1.5, 1.5); hop = Math.max(0, hop - dt * 1.7);
    draw(t); requestAnimationFrame(frame);
  };
  const go = () => { if (calm) return still(); if (!on && seen && !document.hidden) { on = true; last = performance.now(); requestAnimationFrame(frame); } };
  const look = (x, y) => { const r = canvas.getBoundingClientRect(); touched = performance.now(); if (touched < readUntil) return; aim.x = cap((x - r.left - r.width / 2) / 420, -1, 1); aim.y = cap((y - r.top - r.height * .69) / 330, -1, 1); if (calm) still(); };
  addEventListener('pointermove', e => look(e.clientX, e.clientY), { passive: true, signal: bye.signal }); for (const n of ['touchstart', 'touchmove']) addEventListener(n, e => look(e.touches[0].clientX, e.touches[0].clientY), { passive: true, signal: bye.signal });
  const io = new IntersectionObserver(e => { seen = e[0].isIntersecting; go(); }), ro = new ResizeObserver(() => { size(); if (calm) still(); }); io.observe(canvas); ro.observe(canvas); document.addEventListener('visibilitychange', go, { signal: bye.signal });
  size(); go();
  return {
    /* the needle goes to the reading; he glances down at the rows, then makes the face that fits */
    read(deg, hello) { nd.to = deg * Math.PI / 180; now = deg > 30 ? 'bad' : deg > -15 ? 'look' : 'good'; if (hello) { set('joy', 1600); hop = calm ? 0 : 1; } else { readUntil = performance.now() + 1100; set(now === 'bad' ? 'oh' : now, 700); } if (calm) { set(now); still(); } },
    hi() { set('joy', 1500); hop = calm ? 0 : 1; if (calm) still(); },
    stop() { bye.abort(); io.disconnect(); ro.disconnect(); gl.getExtension('WEBGL_lose_context')?.loseContext(); }
  };
}

const sim = document.getElementById('sim'); let him = null, spot = null; if (!sim) return;
const shown = hello => { const p = sim.querySelector('.pp:not([hidden])'); if (p && him) him.read(+p.getAttribute('data-a') || 0, hello); };
/* the demo game empties the tile and puts it back: he goes and comes with it */
const attach = () => {
  const b = sim.querySelector('.bud'); if (b === spot) return;
  if (him) him.stop(); him = null; spot = b; if (!b) return;
  b.querySelectorAll('canvas').forEach(c => c.remove()); b.classList.remove('on');
  const c = document.createElement('canvas'); c.setAttribute('aria-hidden', 'true'); b.append(c);
  try { him = startBuddy(c); } catch (e) { him = null; }
  if (him) { b.classList.add('on'); shown(true); } else c.remove();
};
sim.addEventListener('click', e => {
  if (!him) return;
  if (e.target.closest('.ptabs [data-p]')) shown(false);
  else if (e.target.closest('.bud')) him.hi();
});
new MutationObserver(attach).observe(sim, { childList: true, subtree: true }); attach();
})();
