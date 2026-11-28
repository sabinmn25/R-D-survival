// Exact port of .NET / Mono System.Random(int seed) (Knuth subtractive generator), so the map matches Unity.
export class DotNetRandom {
  constructor(seed) {
    const MBIG = 2147483647, MSEED = 161803398;
    this.MBIG = MBIG;
    const a = new Array(56).fill(0);
    let sub = seed === -2147483648 ? MBIG : Math.abs(seed);
    let mj = MSEED - sub;
    a[55] = mj;
    let mk = 1;
    for (let i = 1; i < 55; i++) {
      const ii = (21 * i) % 55;
      a[ii] = mk;
      mk = mj - mk;
      if (mk < 0) mk += MBIG;
      mj = a[ii];
    }
    for (let k = 1; k < 5; k++)
      for (let i = 1; i < 56; i++) {
        a[i] -= a[1 + ((i + 30) % 55)];
        if (a[i] < 0) a[i] += MBIG;
      }
    this.a = a; this.inext = 0; this.inextp = 21;
  }
  internalSample() {
    let n = this.inext, np = this.inextp;
    if (++n >= 56) n = 1;
    if (++np >= 56) np = 1;
    let r = this.a[n] - this.a[np];
    if (r === this.MBIG) r--;
    if (r < 0) r += this.MBIG;
    this.a[n] = r; this.inext = n; this.inextp = np;
    return r;
  }
  NextDouble() { return this.internalSample() * (1.0 / this.MBIG); }
  Next(a, b) {
    if (b === undefined) return Math.floor(this.NextDouble() * a);
    return Math.floor(this.NextDouble() * (b - a)) + a;
  }
}
