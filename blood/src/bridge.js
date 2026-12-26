// One Wasm instance per run. Each has a single persistent buffer, and releasing a
// run releases its entire address space. The data contract is in PORT.md.
let program
export async function connect(bytes) {
  program = await WebAssembly.compile(bytes)
  if (WebAssembly.Module.imports(program).length) throw Error('Unexpected Blood host dependency')
}
export function instance() {
  const wasm = new WebAssembly.Instance(program).exports
  wasm.__wasm_call_ctors?.()
  const length = 4096
  const ptr = wasm.blood_alloc(length * 8, 16) >>> 0
  if (!ptr) throw Error('Blood could not allocate a shift')
  const state = new Float64Array(wasm.memory.buffer,ptr,length)
  state.fill(0)
  return {state, wasm, call:(name,...args)=>wasm['taxi_'+name](ptr,length,...args)}
}
