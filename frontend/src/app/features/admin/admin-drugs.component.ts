import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { DrugDto } from '../../core/models/drug.model';
import { DrugService } from '../../core/services/drug.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';
import { StatusBadgeComponent } from '../../shared/components/status-badge.component';

@Component({
  selector: 'app-admin-drugs',
  standalone: true,
  imports: [FormsModule, ReactiveFormsModule, CurrencyPipe, DatePipe, StatusBadgeComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Drug Management</h1>
        <p class="page-subtitle">Add, edit, search, and remove medicines in the catalog</p>
      </div>
      <button type="button" class="btn btn-primary" (click)="openCreate()">+ Add Drug</button>
    </div>

    <div class="card mb-2">
      <div class="toolbar" style="margin-bottom: 0;">
        <input
          type="text"
          class="form-control search-input"
          placeholder="Search drugs by name..."
          [(ngModel)]="searchTerm"
          (keyup.enter)="onSearch()"
        />
        <button type="button" class="btn btn-secondary" (click)="onSearch()">Search</button>
        @if (searchTerm) {
          <button type="button" class="btn btn-secondary" (click)="resetSearch()">Reset</button>
        }
      </div>
    </div>

    <div class="card">
      @if (loading()) {
        <div class="loading-state">Loading drugs...</div>
      } @else if (drugs().length === 0) {
        <div class="empty-state">No drugs found.</div>
      } @else {
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>ID</th>
                <th>Name</th>
                <th>Price</th>
                <th>Stock</th>
                <th>Min Stock</th>
                <th>Expiry Date</th>
                <th>Status</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (d of drugs(); track d.drugId) {
                <tr>
                  <td>#{{ d.drugId }}</td>
                  <td><strong>{{ d.drugName }}</strong></td>
                  <td>{{ d.price | currency:'INR' }}</td>
                  <td>{{ d.quantity }}</td>
                  <td>{{ d.minimumStockQuantity }}</td>
                  <td>{{ d.expiryDate | date:'mediumDate' }}</td>
                  <td>
                    @if (d.isExpired) {
                      <app-status-badge status="Expired" />
                    } @else if (d.isLowStock) {
                      <app-status-badge status="Low Stock" />
                    } @else if (!d.isAvailable) {
                      <app-status-badge status="Unavailable" />
                    } @else {
                      <app-status-badge status="Available" />
                    }
                  </td>
                  <td>
                    <div class="actions-cell">
                      <button type="button" class="btn btn-secondary btn-sm" (click)="openEdit(d)">Edit</button>
                      <button type="button" class="btn btn-danger btn-sm" (click)="deleteDrug(d)">Delete</button>
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>

    @if (modalOpen()) {
      <div class="modal-backdrop">
        <div class="modal-card">
          <div class="modal-header">
            <h2 class="card-title">{{ editingDrug() ? 'Edit Drug' : 'Add New Drug' }}</h2>
            <button type="button" class="btn btn-secondary btn-sm" (click)="closeModal()">✕</button>
          </div>

          @if (formError()) {
            <div class="alert alert-error">{{ formError() }}</div>
          }

          <form [formGroup]="form" (ngSubmit)="saveDrug()">
            <div class="form-group">
              <label class="form-label">Drug Name</label>
              <input type="text" class="form-control" formControlName="drugName" />
            </div>

            <div class="form-group">
              <label class="form-label">Description</label>
              <input type="text" class="form-control" formControlName="description" />
            </div>

            <div class="form-grid">
              <div class="form-group">
                <label class="form-label">Selling Price (INR)</label>
                <input type="number" step="0.01" class="form-control" formControlName="price" />
              </div>
              <div class="form-group">
                <label class="form-label">Quantity</label>
                <input type="number" class="form-control" formControlName="quantity" />
              </div>
              <div class="form-group">
                <label class="form-label">Min Stock Quantity</label>
                <input type="number" class="form-control" formControlName="minimumStockQuantity" />
              </div>
            </div>

            <div class="form-grid">
              <div class="form-group">
                <label class="form-label">Manufacturing Date</label>
                <input type="date" class="form-control" formControlName="manufacturingDate" />
              </div>
              <div class="form-group">
                <label class="form-label">Expiry Date</label>
                <input type="date" class="form-control" formControlName="expiryDate" />
              </div>
            </div>

            <div class="form-group">
              <label style="display: flex; align-items: center; gap: 0.5rem; font-weight: 600;">
                <input type="checkbox" formControlName="isAvailable" />
                Available for ordering
              </label>
            </div>

            <div class="modal-footer">
              <button type="button" class="btn btn-secondary" (click)="closeModal()">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="saving()">
                {{ saving() ? 'Saving...' : 'Save Drug' }}
              </button>
            </div>
          </form>
        </div>
      </div>
    }
  `,
})
export class AdminDrugsComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly drugService = inject(DrugService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly modalOpen = signal(false);
  readonly formError = signal<string | null>(null);
  readonly editingDrug = signal<DrugDto | null>(null);
  readonly drugs = signal<DrugDto[]>([]);
  searchTerm = '';

  readonly form = this.fb.nonNullable.group({
    drugName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(150)]],
    description: ['', [Validators.maxLength(500)]],
    price: [10, [Validators.required, Validators.min(0.01)]],
    quantity: [50, [Validators.required, Validators.min(1)]],
    minimumStockQuantity: [20, [Validators.required, Validators.min(5)]],
    manufacturingDate: ['', Validators.required],
    expiryDate: ['', Validators.required],
    isAvailable: [true],
  });

  ngOnInit(): void {
    this.loadDrugs();
  }

  loadDrugs(): void {
    this.loading.set(true);
    this.drugService.getAll().subscribe({
      next: (list) => {
        this.drugs.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load drugs.'));
      },
    });
  }

  onSearch(): void {
    if (!this.searchTerm.trim()) {
      this.loadDrugs();
      return;
    }
    this.loading.set(true);
    this.drugService.search(this.searchTerm).subscribe({
      next: (list) => {
        this.drugs.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Search failed.'));
      },
    });
  }

  resetSearch(): void {
    this.searchTerm = '';
    this.loadDrugs();
  }

  openCreate(): void {
    this.editingDrug.set(null);
    this.formError.set(null);
    this.form.reset({
      drugName: '',
      description: '',
      price: 10,
      quantity: 50,
      minimumStockQuantity: 20,
      manufacturingDate: '',
      expiryDate: '',
      isAvailable: true,
    });
    this.modalOpen.set(true);
  }

  openEdit(d: DrugDto): void {
    this.editingDrug.set(d);
    this.formError.set(null);
    this.form.patchValue({
      drugName: d.drugName,
      description: d.description ?? '',
      price: d.price,
      quantity: d.quantity,
      minimumStockQuantity: d.minimumStockQuantity,
      manufacturingDate: d.manufacturingDate.slice(0, 10),
      expiryDate: d.expiryDate.slice(0, 10),
      isAvailable: d.isAvailable,
    });
    this.modalOpen.set(true);
  }

  closeModal(): void {
    this.modalOpen.set(false);
  }

  saveDrug(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.formError.set('Please fill all required fields with valid values.');
      return;
    }
    this.saving.set(true);
    this.formError.set(null);
    const payload = this.form.getRawValue();
    const editing = this.editingDrug();

    const req$ = editing
      ? this.drugService.update(editing.drugId, payload)
      : this.drugService.create(payload);

    req$.subscribe({
      next: () => {
        this.saving.set(false);
        this.modalOpen.set(false);
        this.toast.success(editing ? 'Drug updated successfully.' : 'Drug created successfully.');
        this.loadDrugs();
      },
      error: (err) => {
        this.saving.set(false);
        this.formError.set(extractApiError(err, 'Failed to save drug.'));
      },
    });
  }

  deleteDrug(d: DrugDto): void {
    if (!confirm(`Delete "${d.drugName}"?`)) return;
    this.drugService.delete(d.drugId).subscribe({
      next: () => {
        this.toast.success(`"${d.drugName}" deleted.`);
        this.loadDrugs();
      },
      error: (err) => this.toast.error(extractApiError(err, 'Could not delete drug.')),
    });
  }
}
