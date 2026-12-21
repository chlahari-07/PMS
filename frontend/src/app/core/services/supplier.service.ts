import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { CreateSupplierDto, SupplierDto, UpdateSupplierDto } from '../models/drug.model';

@Injectable({ providedIn: 'root' })
export class SupplierService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/suppliers';

  getAll(): Observable<SupplierDto[]> {
    return this.http.get<SupplierDto[]>(this.baseUrl);
  }

  getById(id: number): Observable<SupplierDto> {
    return this.http.get<SupplierDto>(`${this.baseUrl}/${id}`);
  }

  create(dto: CreateSupplierDto): Observable<SupplierDto> {
    return this.http.post<SupplierDto>(this.baseUrl, dto);
  }

  update(id: number, dto: UpdateSupplierDto): Observable<SupplierDto> {
    return this.http.put<SupplierDto>(`${this.baseUrl}/${id}`, dto);
  }

  delete(id: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.baseUrl}/${id}`);
  }
}
