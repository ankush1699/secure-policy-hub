import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { PolicyFormPage } from './policy-form-page';

const draft = {
  id: 'p1',
  number: 'POL-1',
  customerId: 'c1',
  customerName: 'Cora',
  type: 'Auto',
  status: 'Draft',
  premium: 500,
  coverageLimit: 1000,
  startDate: '2026-01-01',
  endDate: '2027-01-01',
  version: 3,
};

describe('PolicyFormPage', () => {
  let fixture: ComponentFixture<PolicyFormPage>;
  let api: HttpTestingController;
  let page: HTMLElement;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(PolicyFormPage);
    api = TestBed.inject(HttpTestingController);
    page = fixture.nativeElement as HTMLElement;
  });

  const type = (field: string, value: string) => {
    const input = page.querySelector<HTMLInputElement>(`[formControlName=${field}]`);
    if (input) {
      input.value = value;
      input.dispatchEvent(new Event('input'));
    }
  };
  const submit = () => page.querySelector('form')?.dispatchEvent(new Event('submit'));

  it('sends the version it loaded, so that a parallel edit is noticed', async () => {
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture.componentRef.setInput('id', 'p1');
    TestBed.tick();
    api.expectOne('/api/v1/policies/p1').flush(draft);
    await fixture.whenStable();

    type('premium', '750');
    submit();

    const request = api.expectOne({ method: 'PUT', url: '/api/v1/policies/p1' });
    expect(request.request.body).toEqual({
      type: 'Auto',
      premium: 750,
      coverageLimit: 1000,
      startDate: '2026-01-01',
      endDate: '2027-01-01',
      version: 3,
    });
    request.flush({ detail: 'Someone else changed this record.' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    expect(page.querySelector('[role=alert]')?.textContent).toContain('Someone else changed this record.');
  });

  it('does not send a period that ends before it starts', async () => {
    TestBed.tick();
    api.expectOne('/api/v1/customers').flush([{ id: 'c1', name: 'Cora' }]);
    await fixture.whenStable();

    type('startDate', '2026-05-01');
    type('endDate', '2026-04-01');
    submit();
    await fixture.whenStable();

    api.expectNone('/api/v1/policies');
    expect(page.textContent).toContain('The end date must be after the start date.');
  });
});
