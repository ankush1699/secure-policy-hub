import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Router, RouterLink } from '@angular/router';
import { describeError } from '../../core/api/errors';
import { AuthService } from '../../core/auth/auth.service';
import { CodeForm } from '../../shared/code-form';

@Component({
  selector: 'app-login-page',
  imports: [
    CodeForm,
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    RouterLink,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined" class="narrow">
      <h1>Sign in</h1>
      @if (challenge(); as current) {
        <p>Enter the code from your authenticator app, or one of your recovery codes.</p>
        <app-code-form action="Continue" [busy]="busy()" [error]="error()" (entered)="complete(current, $event)" />
        <button matButton type="button" (click)="startAgain()">Start again</button>
      } @else {
        <form [formGroup]="form" (ngSubmit)="submit()">
          <mat-form-field appearance="outline">
            <mat-label>Email</mat-label>
            <input matInput type="email" formControlName="email" autocomplete="username" />
            <mat-error>Enter your email address.</mat-error>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>Password</mat-label>
            <input matInput type="password" formControlName="password" autocomplete="current-password" />
            <mat-error>Enter your password.</mat-error>
          </mat-form-field>
          @if (error()) {
            <p class="error" role="alert">{{ error() }}</p>
          }
          <button matButton="filled" type="submit" [disabled]="busy()">
            {{ busy() ? 'Signing in…' : 'Sign in' }}
          </button>
        </form>
        <p>New here? <a routerLink="/register">Create an account</a></p>
      }
    </mat-card>
  `,
})
export class LoginPage {
  readonly returnUrl = input<string>();

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly challenge = signal<string | null>(null);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected submit(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.busy()) {
      return;
    }
    this.busy.set(true);
    this.error.set('');
    const { email, password } = this.form.getRawValue();
    this.auth.login(email, password).subscribe({
      next: (challenge) => {
        this.busy.set(false);
        this.challenge.set(challenge);
        if (!challenge) {
          this.open();
        }
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(describeError(error));
        this.form.controls.password.reset();
      },
    });
  }

  protected complete(challenge: string, code: string): void {
    this.busy.set(true);
    this.error.set('');
    this.auth.completeLogin(challenge, code).subscribe({
      next: () => this.open(),
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(describeError(error));
      },
    });
  }

  protected startAgain(): void {
    this.challenge.set(null);
    this.error.set('');
    this.form.controls.password.reset();
  }

  private open(): void {
    // The router only knows addresses inside this app, so a returnUrl cannot lead to another site.
    void this.router.navigateByUrl(this.returnUrl() ?? '/');
  }
}
