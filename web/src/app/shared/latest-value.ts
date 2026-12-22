import { HttpResourceRef } from '@angular/common/http';
import { Signal, linkedSignal } from '@angular/core';

/** Keeps showing the previous page of a list while the next one loads, so the screen does not jump. */
export function latestValue<T>(resource: HttpResourceRef<T | undefined>): Signal<T | undefined> {
  return linkedSignal<T | undefined, T | undefined>({
    source: () => (resource.hasValue() ? resource.value() : undefined),
    computation: (value, previous) => value ?? previous?.value,
  });
}
