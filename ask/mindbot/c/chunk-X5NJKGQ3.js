var r=new Map;function i(t,n){let e=r.get(t);return e||(e=n(),r.set(t,e),e.catch(()=>{r.delete(t)}),e)}export{i as a};
