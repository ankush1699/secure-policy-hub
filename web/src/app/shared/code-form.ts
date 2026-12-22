import { ChangeDetectionStrategy, Component, effect, input, output } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';

/** One field for a code from the authenticator app or a recovery code. */
@Component({
  selector: 'app-code-form',
  imports: [MatButtonModule, MatFormFieldModule, MatInputModule, ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form (submit)="submit($event)">
      <mat-form-field appearance="outline">
        <mat-label>Code</mat-label>
        <input matInput [formControl]="code" autocomplete="one-time-code" autocapitalize="off" spellcheck="false" />
        <mat-error>Enter a code.</mat-error>
      </mat-form-field>
      @if (error()) {
        <p class="error" role="alert">{{ error() }}</p>
      }
      <button matButton="filled" type="submit" [disabled]="busy()">{{ action() }}</button>
    </form>
  `,
  styles: `
    form {
      display: grid;
      gap: 0.75rem;
      max-width: 24rem;
    }
    p {
      margin: 0;
    }
  `,
})
export class CodeForm {
  readonly action = input.required<string>();
  readonly busy = input(false);
  readonly error = input('');
  readonly entered = output<string>();
  protected readonly code = new FormControl('', { nonNullable: true, validators: Validators.required });

  constructor() {
    // A refused code never works later, so the field starts empty again.
    effect(() => {
      if (this.error()) {
        this.code.reset();
      }
    });
  }

  protected submit(event: Event): void {
    event.preventDefault();
    this.code.markAsTouched();
    if (this.code.valid && !this.busy()) {
      this.entered.emit(this.code.value);
    }
  }
}
