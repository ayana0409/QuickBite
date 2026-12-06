import { Type } from 'class-transformer';
import {
    IsArray,
    ArrayMinSize,
    ArrayMaxSize,
    IsString,
    IsOptional,
    Matches,
    ValidateNested,
} from 'class-validator';

class GeoDto {
    @IsString()
    type!: string;

    @IsArray()
    @ArrayMinSize(2)
    @ArrayMaxSize(2)
    coordinates!: [number, number];
}

class AddressDto {
    @IsString()
    line1!: string;

    @IsString()
    ward!: string;

    @IsOptional()
    @IsString()
    district?: string;

    @IsString()
    city!: string;

    @ValidateNested()
    @Type(() => GeoDto)
    geo!: GeoDto;
}

export class CreateRestaurantDto {
    // Accepts both standard RFC 4122 UUIDs and ABP Sequential GUIDs (8-4-4-4-12 hex format)
    @IsString()
    @Matches(
        /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/,
        { message: 'ownerId must be a valid UUID' },
    )
    ownerId!: string;

    @IsString()
    name!: string;

    @IsString()
    slug!: string;

    @ValidateNested()
    @Type(() => AddressDto)
    address!: AddressDto;
}