// Run inside the launcher's web view, using a synthetic catalog.
(function () {
  const el = id => document.getElementById(id);
  const check = (pass, msg) => { if (!pass) throw new Error(msg); };
  try {
    const s = window.testState;
    s.official.mode = true;
    s.official.rows = Array.from({length: 600}, (_,i) =>
      ({id:'1.21.'+i, type:'Release', time:'2026-12-19T00:00:00',local:'Available'}));
    s.official.selId='1.21.234';
    s.official.dlEnabled=true;
    s.official.status='Selected 1.21.234';
    window.__zstate(s);
    document.querySelector('[data-page="library"]').click();
    const view = el('offViewport'), btn = el('offDownloadBtn');
    const top = btn.getBoundingClientRect().top;
    check(view.scrollHeight > view.clientHeight && view.clientHeight > 60,'No list scrolling');
    check(top > 0 && btn.getBoundingClientRect().bottom <= innerHeight && !btn.disabled,'Button clipped');
    check(!el('busyChip').offsetHeight && !el('offEmpty').offsetHeight,'Hidden notice leaked');
    view.scrollTop = view.scrollHeight;
    check(view.scrollTop>0 && btn.getBoundingClientRect().top === top,'Button moved');
    check(Math.abs(view.getBoundingClientRect().top - view.querySelector('th').getBoundingClientRect().top)<2,'Header moved');
    check(el('offRows').lastChild.getBoundingClientRect().bottom <= top+1,'Last row obscured');
    const t={title:'Test',detail:'Assets',percent:41,state:'running',canCancel:true};
    window.__ztask(t);
    check(el('taskTrack').getAttribute('aria-valuenow')==='41' && el('taskCancel').offsetHeight && !el('taskClose').offsetHeight,'Missing progress');
    check(document.querySelector('.window').hasAttribute('inert'),'Background interactive');
    window.__ztask({...t,state:'success',percent:100});
    check(el('taskClose').offsetHeight && !el('taskCancel').offsetHeight,'Completion controls');
    el('taskClose').click();
    check(!el('taskShade').offsetHeight && !document.querySelector('.window').hasAttribute('inert'),'Modal stuck');
    return 'PASS '+innerWidth+'x'+innerHeight+' · '+view.clientHeight+'px';
  } catch(e){return 'FAIL '+String(e);}
})()
