import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { ClaimFormPage } from './claim-form-page';

describe('ClaimFormPage', () => {
  it('repeats a failed request with the same idempotency key', async () => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const api = TestBed.inject(HttpTestingController);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(ClaimFormPage);
    fixture.componentRef.setInput('id', 'p1');
    TestBed.tick();
    api.expectOne('/api/v1/policies/p1').flush({ number: 'POL-1', remainingCoverage: 100 });
    await fixture.whenStable();
    const page = fixture.nativeElement as HTMLElement;
    const values = ['50', '2026-01-01', 'Broken window'];
    page.querySelectorAll<HTMLInputElement>('input, textarea').forEach((field, index) => {
      field.value = values[index] ?? '';
      field.dispatchEvent(new Event('input'));
    });
    const send = () => {
      page.querySelector('form')?.dispatchEvent(new Event('submit'));
      return api.expectOne('/api/v1/policies/p1/claims');
    };

    const first = send();
    first.error(new ProgressEvent('lost connection'));
    const second = send();
    second.flush({ id: 'c1' });

    expect(first.request.headers.get('Idempotency-Key')).toMatch(/^[0-9a-f-]{36}$/);
    expect(second.request.headers.get('Idempotency-Key')).toBe(first.request.headers.get('Idempotency-Key'));
    expect(navigate).toHaveBeenCalledWith(['/claims', 'c1']);
  });
});
