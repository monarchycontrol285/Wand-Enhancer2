// Real excerpts from a Wand 12.76.0 install (app.asar), used by test-patch-locators.ps1.
// Stubs below only give the excerpts a valid scope; the code itself is unmodified.
const Qt = { whenReady: () => ({ then: () => {} }), commandLine: {}, setAppUserModelId() {} };
function expectUpdateFeedUrl(e, f) { return f(e); }
function checkForUpdate(e) { return e; }
const registerHandler = () => {};
function run() {}
let un = null;
un = Qt.commandLine.getSwitchValue("wemod-env") || null; Qt.whenReady().then(run);
registerHandler("ACTION_CHECK_FOR_UPDATE",(e=>expectUpdateFeedUrl(e,(e=>checkForUpdate(e)))));
const i=e=>!!e?.subscription;
class Launcher {
  constructor() { this.trainer = null; this.#M = null; }
  launch(e){if(this.trainer||this.#M)throw new F("Attempted to start a trainer when one is already running.");this.#M=new b.HL,this.launching=e;const t=(0,a.randomUUID)(),r=this.#j.createSessionTracer(t),i=this.#R(e,this.#M,t,r);return this.#U=i.then(h.Y,h.Y).finally(()=>{this.#U=null}),i}
  #M;
  #R;
  #U;
  #j;
}

globalThis.__wandFixtureKeep = [i, Launcher, run, expectUpdateFeedUrl];
