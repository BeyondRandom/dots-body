'use strict';

// Control changes are synchronous; work admitted under an older epoch cannot
// become valid again merely because someone pressed Resume later.
class ControlGate {
  constructor() { this.manual = false; this.epoch = 0; }
  set(manual) { this.manual = manual; this.epoch++; }
  ticket() { return this.epoch; }
  check(epoch) {
    if (this.manual || epoch !== this.epoch) {
      const error = Error('Control changed. Observe again before submitting a new action.');
      error.code = this.manual ? 'MANUAL_TAKEOVER' : 'CONTROL_CHANGED';
      throw error;
    }
  }
}
module.exports = {ControlGate};
